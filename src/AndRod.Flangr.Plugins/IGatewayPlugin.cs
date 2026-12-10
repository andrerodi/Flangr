using Microsoft.AspNetCore.Builder;

namespace AndRod.Flangr.Plugins;

/// <summary>
/// The entry point of a plugin: one public class with a public parameterless constructor in the plugin's main
/// assembly. The gateway calls its steps in order and skips a plugin whose step throws.
/// </summary>
/// <remarks>
/// <para>
/// A plugin is <em>skipped</em> when it cannot be loaded or <see cref="ConfigureServices"/> throws: none of its
/// registrations stay and none of its code runs again.
/// </para>
/// <para>
/// A plugin <em>fails</em> when <see cref="Configure"/> or <see cref="InitializeAsync"/> throws, once the application
/// is built: its sign-in methods, session checks (so its users' sessions end), sign-in buttons, Settings menu items
/// and pages are switched off; the other services it registered stay registered, as do endpoints it mapped before
/// it threw.
/// </para>
/// </remarks>
public interface IGatewayPlugin
{
    /// <summary>The name shown on the license page; unique among the loaded plugins.</summary>
    string Name { get; }

    /// <summary>Registers the plugin's services, before the application is built.</summary>
    void ConfigureServices(PluginContext context);

    /// <summary>Adds the plugin's endpoints, after the core's.</summary>
    void Configure(WebApplication app) { }

    /// <summary>Prepares the plugin's data once the core database is up to date.</summary>
    Task InitializeAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
}
