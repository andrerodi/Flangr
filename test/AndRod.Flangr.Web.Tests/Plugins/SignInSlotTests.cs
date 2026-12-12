using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Plugins;

/// <summary>A plugin signs users in with a password, keeps their sessions and shows a button on the sign-in page.</summary>
public sealed partial class SignInSlotTests : IDisposable
{
    private const string PASSWORD = "correct horse battery";

    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> WithPlugin(AppFactory factory, bool hideButton = false, string? throwIn = null)
    {
        _plugins.AddTestPlugin();
        return factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", _plugins.Root);
            b.UseSetting("TestPlugin:HideButton", hideButton ? "true" : "false");
            b.UseSetting("TestPlugin:ThrowIn", throwIn);
        });
    }

    private static HttpClient NewClient(WebApplicationFactory<Program> app) =>
        app.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );

    private static string Path(HttpResponseMessage response) =>
        response.Headers.Location is { } l ? (l.IsAbsoluteUri ? l.PathAndQuery : l.OriginalString) : "";

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    [GeneratedRegex("<hr[^>]*class=\"mud-divider")]
    private static partial Regex Divider();

    private static async Task<HttpResponseMessage> PostSignInAsync(HttpClient client, string user, string password)
    {
        string html = await client.GetStringAsync("/signin", Ct);
        Match match = TokenInput().Match(html);
        Assert.True(match.Success, "No antiforgery token in the form.");
        return await client.PostAsync(
            "/signin",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(match.Groups[1].Value),
                    ["_handler"] = "signin",
                    ["Input.UserName"] = user,
                    ["Input.Password"] = password,
                }
            ),
            Ct
        );
    }

    private static async Task AssertSignedInAsync(HttpClient client, HttpResponseMessage signIn)
    {
        Assert.Equal(HttpStatusCode.Found, signIn.StatusCode);
        Assert.Equal("/", Path(signIn));
        Assert.Contains(signIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flangr.auth="));

        HttpResponseMessage home = await client.GetAsync("/", Ct);
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
    }

    [Fact]
    public async Task PluginPasswordMethod_SignsIn()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        HttpClient client = NewClient(app);

        await AssertSignedInAsync(client, await PostSignInAsync(client, "plugin-user", "plugin-pass"));
    }

    [Fact]
    public async Task PluginPasswordMethod_WrongPassword_IsRefused()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);

        HttpResponseMessage response = await PostSignInAsync(NewClient(app), "plugin-user", "wrong");

        Assert.NotEqual(HttpStatusCode.Found, response.StatusCode);
        Assert.Contains("User name or password is wrong.", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task PluginSession_EndsWhenItsCheckSaysSo()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        HttpClient client = NewClient(app);
        await AssertSignedInAsync(client, await PostSignInAsync(client, "plugin-user", "plugin-pass"));

        HttpResponseMessage ended = await NewClient(app).PostAsync("/test-plugin/end-sessions", null, Ct);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);

        HttpResponseMessage home = await client.GetAsync("/", Ct);
        Assert.Equal(HttpStatusCode.Found, home.StatusCode);
        Assert.StartsWith("/signin", Path(home));
    }

    [Fact]
    public async Task PluginButton_IsShownOnTheSignInPage()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);

        string html = await NewClient(app).GetStringAsync("/signin?returnUrl=%2Fnodes", Ct);

        Assert.Contains("id=\"test-plugin-signin\"", html);
        Assert.Equal(ExpectedDividers(app) + 1, Divider().Count(html));
    }

    [Fact]
    public async Task PluginButton_HiddenByItsPredicate()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory, hideButton: true);

        string html = await NewClient(app).GetStringAsync("/signin", Ct);

        Assert.DoesNotContain("test-plugin-signin", html);
        Assert.Equal(ExpectedDividers(app), Divider().Count(html));
    }

    [Theory]
    [InlineData("Configure")]
    [InlineData("Initialize")]
    public async Task FailedPlugin_ItsSignInSlotsAreOff_LocalSignInStillWorks(string step)
    {
        using AppFactory factory = new();
        await factory.CreateLocalUserAsync("ann", PASSWORD, Role.Viewer);
        using WebApplicationFactory<Program> app = WithPlugin(factory, throwIn: step);
        HttpClient client = NewClient(app);

        string page = await client.GetStringAsync("/signin", Ct);
        Assert.Equal(PluginState.Failed, Assert.Single(app.Services.GetRequiredService<PluginCatalog>().Entries).State);
        Assert.DoesNotContain("test-plugin-signin", page);
        Assert.Equal(ExpectedDividers(app), Divider().Count(page));

        HttpResponseMessage plugin = await PostSignInAsync(client, "plugin-user", "plugin-pass");
        Assert.NotEqual(HttpStatusCode.Found, plugin.StatusCode);
        Assert.Contains("User name or password is wrong.", await plugin.Content.ReadAsStringAsync(Ct));

        await AssertSignedInAsync(client, await PostSignInAsync(client, "ann", PASSWORD));
    }

    [Fact]
    public async Task NoPlugins_LocalSignInStillWorks()
    {
        using AppFactory factory = new();
        await factory.CreateLocalUserAsync("ann", PASSWORD, Role.Viewer);
        HttpClient client = NewClient(factory);

        string page = await client.GetStringAsync("/signin", Ct);
        Assert.Equal(ExpectedDividers(factory), Divider().Count(page));

        await AssertSignedInAsync(client, await PostSignInAsync(client, "ann", PASSWORD));
    }

    // The first-start link has a divider of its own while the setup code is active.
    private static int ExpectedDividers(WebApplicationFactory<Program> app) =>
        app.Services.GetRequiredService<ISetupCode>().IsActive ? 1 : 0;
}
