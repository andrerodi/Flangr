using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Plugins;

/// <summary>A plugin adds a routed page and an item to the Settings menu.</summary>
public sealed partial class PluginPageTests : IDisposable
{
    private const string PASSWORD = "correct horse battery";

    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> WithPlugin(AppFactory factory, string? throwIn = null)
    {
        _plugins.AddTestPlugin();
        return factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", _plugins.Root);
            b.UseSetting("TestPlugin:ThrowIn", throwIn);
        });
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> app, Role role)
    {
        string name = "plg" + Guid.NewGuid().ToString("N")[..10];
        using (IServiceScope scope = app.Services.CreateScope())
        {
            UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
            IdentityResult created = await users.CreateAsync(
                new LocalUser { UserName = name, DisplayName = name + " Display", Role = role },
                PASSWORD
            );
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Code)));
        }

        HttpClient client = app.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );

        string html = await client.GetStringAsync("/signin", Ct);
        HttpResponseMessage response = await client.PostAsync(
            "/signin",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(TokenInput().Match(html).Groups[1].Value),
                    ["_handler"] = "signin",
                    ["Input.UserName"] = name,
                    ["Input.Password"] = PASSWORD,
                }
            ),
            Ct
        );
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        return client;
    }

    [Fact]
    public async Task PluginPage_IsRouted()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        HttpClient client = await SignedInAsync(app, Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/test-plugin", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Test plugin page", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task PluginNavItem_IsInTheSettingsMenu()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        HttpClient client = await SignedInAsync(app, Role.Admin);

        string html = await client.GetStringAsync("/", Ct);

        int signIn = html.IndexOf("href=\"settings/sign-in\"", StringComparison.Ordinal);
        int plugin = html.IndexOf("href=\"settings/test-plugin\"", StringComparison.Ordinal);
        int license = html.IndexOf("href=\"settings/license\"", StringComparison.Ordinal);
        Assert.True(signIn >= 0 && license >= 0, "The Settings menu is not shown.");
        Assert.True(signIn < plugin && plugin < license, $"sign-in {signIn}, plugin {plugin}, license {license}");
    }

    [Fact]
    public async Task PluginPage_NeedsAdmin()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        HttpClient client = await SignedInAsync(app, Role.Viewer);

        HttpResponseMessage response = await client.GetAsync("/settings/test-plugin", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/access-denied", response.Headers.Location?.AbsolutePath);
    }

    [Theory]
    [InlineData("Configure")]
    [InlineData("Initialize")]
    public async Task FailedPlugin_HasNoSettingsMenuItem(string step)
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory, throwIn: step);
        HttpClient client = await SignedInAsync(app, Role.Admin);

        string html = await client.GetStringAsync("/", Ct);

        Assert.Contains("href=\"settings/license\"", html);
        Assert.DoesNotContain("href=\"settings/test-plugin\"", html);
    }
}
