using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Plugins;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace AndRod.Flangr.EnterpriseSignIn;

/// <summary>Active Directory and OpenID Connect sign-in.</summary>
public sealed class EnterpriseSignInPlugin : IGatewayPlugin
{
    public const string NAME = "Enterprise sign-in";

    public string Name => NAME;

    public void ConfigureServices(PluginContext context)
    {
        context.Services.AddDbContext<EnterpriseSignInDbContext>(o =>
            context.UseAppDatabase(o, EnterpriseSignInDbContext.HISTORY_TABLE)
        );
        context.Services.AddSingleton<EnterpriseSettingsCache>();
        context.Services.AddScoped<EnterpriseSettingsService>();

        context.Services.AddSingleton<IActiveDirectoryClient, LdapActiveDirectoryClient>();
        context.Services.AddSingleton<IPasswordSignInMethod, ActiveDirectoryPasswordSignIn>();
        context.Services.AddSingleton<ISessionCheck, ActiveDirectorySessionCheck>();
        context.Services.AddSingleton<IUserNameClashCheck, DirectoryNameClashCheck>();

        context.Services.AddOidc();
        context.Services.AddSingleton<ISessionCheck, OidcSessionCheck>();
        context.Services.AddSignInButton<OidcSignInButton>(services =>
            OidcSetup.IsAvailable(services.GetRequiredService<EnterpriseSettingsCache>().CurrentOrOff.Oidc)
        );

        context.Services.AddSettingsNavItem(NAME, "settings/enterprise-sign-in", Icons.Material.Filled.Badge);
    }

    public void Configure(WebApplication app) => app.MapOidcEndpoints();

    /// <summary>Brings the plugin's table up to date and loads its settings.</summary>
    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        await using (AsyncServiceScope scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<EnterpriseSignInDbContext>().Database.MigrateAsync(ct);
        }

        await services.GetRequiredService<EnterpriseSettingsCache>().LoadAsync(ct);
    }
}
