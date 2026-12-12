using AndRod.Flangr.Web.Testing;
using System.Net;
using AndRod.Flangr.Web.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Plugins;

/// <summary>The gateway starts whatever is in its plugins folder.</summary>
public sealed class PluginStartupTests : IDisposable
{
    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private WebApplicationFactory<Program> WithPlugins(AppFactory factory, string? throwIn = null) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", _plugins.Root);
            b.UseSetting("TestPlugin:ThrowIn", throwIn);
        });

    private static async Task AssertSignInPageLoadsAsync(WebApplicationFactory<Program> factory)
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .GetAsync("/signin", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task NoPluginsFolder_SignInPageLoads()
    {
        using AppFactory factory = new();

        await AssertSignInPageLoadsAsync(factory);
        Assert.Empty(factory.Services.GetRequiredService<PluginCatalog>().Entries);
    }

    [Fact]
    public async Task TestPlugin_EndpointAnswers()
    {
        _plugins.AddTestPlugin();
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugins(factory);

        string answer = await app
            .CreateClient()
            .GetStringAsync("/test-plugin/ping", TestContext.Current.CancellationToken);

        Assert.Equal("pong", answer);
        PluginEntry entry = Assert.Single(app.Services.GetRequiredService<PluginCatalog>().Entries);
        Assert.Equal(PluginState.Running, entry.State);
    }

    [Fact]
    public Task ConfigureThrows_GatewayStartsAndPluginFailed() => AssertStepFailsAsync("Configure");

    [Fact]
    public Task InitializeThrows_GatewayStartsAndPluginFailed() => AssertStepFailsAsync("Initialize");

    private async Task AssertStepFailsAsync(string step)
    {
        _plugins.AddTestPlugin();
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugins(factory, throwIn: step);

        await AssertSignInPageLoadsAsync(app);

        PluginEntry entry = Assert.Single(app.Services.GetRequiredService<PluginCatalog>().Entries);
        Assert.Equal(PluginState.Failed, entry.State);
        Assert.StartsWith("Failed to start: ", entry.Problem);
    }

    [Fact]
    public async Task OnlyBrokenPlugins_GatewayStarts()
    {
        _plugins.AddGarbage("Garbage");
        _plugins.AddLooseDll("Loose.dll");
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugins(factory);

        await AssertSignInPageLoadsAsync(app);

        Assert.All(
            app.Services.GetRequiredService<PluginCatalog>().Entries,
            e => Assert.Equal(PluginState.Skipped, e.State)
        );
    }
}
