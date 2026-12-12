using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DependencyInjection;
using AndRod.Flangr.Application.Health;
using AndRod.Flangr.Application.Routes.Running;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Base.DependencyInjection;
using AndRod.Flangr.Domain.DependencyInjection;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using AndRod.Flangr.Infrastructure.Mqtt.DependencyInjection;
using AndRod.Flangr.Infrastructure.OpcUa;
using AndRod.Flangr.Infrastructure.OpcUa.DependencyInjection;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Security;
using AndRod.Flangr.Infrastructure.SystemUsage;
using AndRod.Flangr.Plugins;
using AndRod.Flangr.Web.Components;
using AndRod.Flangr.Web.Health;
using AndRod.Flangr.Web.Plugins;
using AndRod.Flangr.Web.Security;
using AndRod.Flangr.Web.Setup;
using AndRod.Flangr.Web.Telemetry;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry();

string connectionString = builder.Configuration.GetConnectionString("App")
    ?? throw new InvalidOperationException("Connection string 'App' is missing.");
DataProtectionKeyOptions keyOptions = builder
    .Configuration.GetSection(DataProtectionKeyOptions.SECTION_NAME)
    .Get<DataProtectionKeyOptions>()
    ?? throw new InvalidOperationException(
        $"Configuration section '{DataProtectionKeyOptions.SECTION_NAME}' is missing."
    );

string pluginsDirectory =
    builder.Configuration["Plugins:Directory"] ?? Path.Combine(DataDirectory(connectionString), "plugins");

// Plugins uploaded on Settings → Plugins replace their old version before any plugin loads.
IReadOnlyList<PendingInstall> pendingInstalls = PendingPlugins.Apply(pluginsDirectory);

// A broken or mismatched plugin is skipped, never stops the gateway.
PluginCatalog plugins = PluginCatalog.Load(pluginsDirectory, PluginCatalog.HostVersion);
builder.Services.AddSingleton(plugins);
builder.Services.AddSingleton(new PluginDirectory(pluginsDirectory));
builder.Services.AddSingleton<IGatewayRestart, GatewayRestart>();

builder
    .Services.AddBase()
    .AddDomainServices()
    .AddApplicationServices()
    .AddInfrastructure(o => o.UseSqlite(connectionString), keyOptions)
    .AddSetupCode(DataDirectory(connectionString))
    .AddOpcUaInfrastructure(
        o => builder.Configuration.GetSection(OpcUaConnectorOptions.SECTION_NAME).Bind(o),
        o => builder.Configuration.GetSection(OpcUaConnectorOptions.SECTION_NAME).Bind(o)
    )
    .AddMqttInfrastructure()
    .AddRouteRunner(o => builder.Configuration.GetSection(RouteRunnerOptions.SECTION_NAME).Bind(o))
    .AddPartnerHealthMonitor(o => builder.Configuration.GetSection(PartnerHealthOptions.SECTION_NAME).Bind(o))
    .AddFlowStatistics()
    .AddSystemUsage(o =>
    {
        builder.Configuration.GetSection(SystemUsageOptions.SECTION_NAME).Bind(o);
        o.DatabasePath ??= SqliteDatabasePath(connectionString);
    });

// After AddApplicationServices, so it replaces the default that says every kind is available.
builder.Services.AddSingleton<IDataSourceKindAvailability, PluginKindAvailability>();

builder.Services.AddHealthChecks().AddCheck<PartnersHealthCheck>(PartnersHealthCheck.NAME);

HttpsOptions httpsOptions = builder.Configuration.GetSection(HttpsOptions.SECTION_NAME).Get<HttpsOptions>() ?? new HttpsOptions();
// Development keeps the dev certificate and launchSettings; Testing keeps plain HTTP for the in-memory test server.
bool servesHttps = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");
bool isSelfSigned = false;
if (servesHttps)
{
    (X509Certificate2 certificate, isSelfSigned) = HttpsCertificate.Load(
        httpsOptions,
        DataDirectory(connectionString),
        TimeProvider.System
    );
    builder.WebHost.ConfigureKestrel(k => k.ConfigureHttpsDefaults(h => h.ServerCertificate = certificate));
    builder.Services.AddHttpsRedirection(o => o.HttpsPort = httpsOptions.Port);
}

bool behindProxy = httpsOptions.KnownProxies is { Length: > 0 };
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        foreach (string proxy in httpsOptions.KnownProxies!)
        {
            o.KnownProxies.Add(IPAddress.Parse(proxy));
        }
    });
}

builder.Services.AddAppAuthentication();
builder.Services.AddScoped<ScopedMediator>();

builder.Services.AddMudServices();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

plugins.ConfigureServices(
    new PluginContext(
        builder.Services,
        builder.Configuration,
        builder.Environment,
        (o, table) => o.UseSqlite(connectionString, x => x.MigrationsHistoryTable(table))
    )
);
// After the plugins registered theirs: one sign-in method or session check that cannot be created leaves the others
// working, and those of a plugin that failed to start are left out.
builder.Services.IsolateSignInSlotFailures(plugins.IsSwitchedOff);

WebApplication app = builder.Build();

foreach (PendingInstall install in pendingInstalls)
{
    if (install.Problem is null)
    {
        app.Logger.LogInformation("Plugin {Name} installed.", install.Name);
    }
    else
    {
        app.Logger.LogWarning("Plugin {Name} could not be installed: {Problem}", install.Name, install.Problem);
    }
}

plugins.LogStates(app.Logger);

// Creates the database or brings it up to date by applying the pending EF Core migrations.
using (IServiceScope scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

await app.Services.GetRequiredService<SignInSettingsCache>().LoadAsync();
await app.Services.GetRequiredService<SetupCodeFile>().EnsureAsync();
await plugins.InitializeAsync(app.Services, app.Lifetime.ApplicationStopping);

if (behindProxy)
{
    app.UseForwardedHeaders();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// A browser that saw HSTS refuses to let the user past a certificate warning, so it is only sent with a configured
// certificate, never with the self-signed one.
if (servesHttps && !isSelfSigned)
{
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (servesHttps)
{
    // /health stays on plain HTTP for monitoring tools; every other request moves to HTTPS.
    app.UseWhen(c => !c.Request.Path.StartsWithSegments("/health"), b => b.UseHttpsRedirection());
}
else
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();

// Reports the latest partner checks; polling it does not connect to the partners.
app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync }).AllowAnonymous();
app.MapAccountEndpoints();
plugins.Configure(app);
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(plugins.Assemblies.ToArray());

await app.RunAsync();

// The database file of a SQLite connection string; null for an in-memory database.
static string? SqliteDatabasePath(string connectionString)
{
    SqliteConnectionStringBuilder sqlite = new(connectionString);
    return sqlite.Mode == SqliteOpenMode.Memory || sqlite.DataSource is "" or ":memory:" ? null : sqlite.DataSource;
}

// The folder of the SQLite file; the application's base directory for an in-memory database.
static string DataDirectory(string connectionString) =>
    Path.GetDirectoryName(Path.GetFullPath(SqliteDatabasePath(connectionString) ?? Path.Combine(AppContext.BaseDirectory, "app.db")))!;

public partial class Program;
