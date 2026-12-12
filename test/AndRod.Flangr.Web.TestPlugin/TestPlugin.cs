using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Plugins;
using AndRod.Flangr.Plugins.DataSources;
using Humanizer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using MudBlazor;

namespace AndRod.Flangr.Web.TestPlugin;

/// <summary>
/// A plugin for the tests. Config <c>TestPlugin:ThrowIn</c> names the step it throws in: ConfigureServices
/// (after registering its services and removing the core's TimeProvider), Configure or Initialize; a file
/// <c>throw-in-constructor</c> next to its DLL makes its constructor throw. It signs in <c>plugin-user</c> with a password, keeps
/// those sessions until <c>POST /test-plugin/end-sessions</c>, and shows a sign-in button unless
/// <c>TestPlugin:HideButton</c> is true. Its Admin page <c>/settings/test-plugin</c> is in the Settings menu. It adds
/// the data source kind <c>test-source</c> (see TestSourceKindService for its config).
/// </summary>
public sealed class TestPlugin : IGatewayPlugin
{
    public const string FOLDER = "AndRod.Flangr.Web.TestPlugin";
    public const string NAME = "Test plugin";

    private string? _throwIn;

    // A file next to the DLL rather than config, which the constructor has no access to.
    public TestPlugin()
    {
        string folder = Path.GetDirectoryName(typeof(TestPlugin).Assembly.Location)!;
        if (File.Exists(Path.Combine(folder, "throw-in-constructor")))
        {
            throw new InvalidOperationException("Test plugin throws in its constructor.");
        }
    }

    // Calls into Humanizer, so a plugin folder without Humanizer.dll fails as soon as the name is read.
    public string Name => "test plugin".Humanize(LetterCasing.Sentence);

    public void ConfigureServices(PluginContext context)
    {
        _throwIn = context.Configuration["TestPlugin:ThrowIn"];
        context.Services.AddSingleton<TestPluginMarker>();
        context.Services.AddScoped<IPasswordSignInMethod, TestPasswordSignIn>();
        context.Services.AddSingleton<TestSessions>();
        context.Services.AddSingleton<ISessionCheck, TestSessionCheck>();
        context.Services.AddSignInButton<TestSignInButton>(
            sp => !sp.GetRequiredService<IConfiguration>().GetValue<bool>("TestPlugin:HideButton")
        );
        context.Services.AddDbContext<TestPluginDbContext>(o =>
            context.UseAppDatabase(o, TestPluginDbContext.HISTORY_TABLE)
        );
        context.Services.AddSettingsNavItem(NAME, "settings/test-plugin", Icons.Material.Filled.Extension);
        context.Services.AddDataSourceKind<TestSourceForm, TestSourceSettings, TestSourceKindService>(
            TestSourceKindService.PLUGIN_TYPE,
            TestSourceKindService.DISPLAY_NAME,
            Icons.Material.Filled.Science
        );
        if (_throwIn == "ConfigureServices")
        {
            // Changes a core registration too, which the gateway must put back.
            context.Services.RemoveAll<TimeProvider>();
        }

        ThrowIfAsked("ConfigureServices");
    }

    public void Configure(WebApplication app)
    {
        ThrowIfAsked("Configure");
        app.MapGet("/test-plugin/ping", () => "pong").AllowAnonymous();
        app.MapGet("/test-plugin/notes", async (TestPluginDbContext db) => (await db.Notes.CountAsync()).ToString())
            .AllowAnonymous();
        app.MapPost(
                "/test-plugin/end-sessions",
                (TestSessions sessions) =>
                {
                    sessions.Ended = true;
                    return Results.Ok();
                }
            )
            .AllowAnonymous()
            .DisableAntiforgery();
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        ThrowIfAsked("Initialize");
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TestPluginDbContext>().Database.MigrateAsync(ct);
    }

    private void ThrowIfAsked(string step)
    {
        if (_throwIn == step)
        {
            throw new InvalidOperationException($"Test plugin throws in {step}.");
        }
    }
}

/// <summary>Registered by the test plugin, so tests can see its services.</summary>
public sealed class TestPluginMarker;
