using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;
using System.Net;
using System.Text.RegularExpressions;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Pages;

/// <summary>
/// The installed plugin's settings page and OpenID Connect test result page, rendered by the gateway over HTTP.
/// </summary>
public sealed partial class EnterpriseSignInSettingsPageTests(OidcPluginFixture fixture) : IClassFixture<OidcPluginFixture>
{
    private const string PAGE = "/settings/enterprise-sign-in";
    private const string RESULT_PAGE = "/settings/sign-in/oidc-test/";

    private const string AD_SECRET = "ad-secret-plain-7731";
    private const string OIDC_SECRET = "oidc-secret-plain-9942";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EnterprisePluginFixture Plugin => fixture.Plugin;

    // ------------------------------------------------------------------ who sees it

    [Fact]
    public async Task NavMenu_PluginInstalled_ShowsEnterpriseSignIn()
    {
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Ct));

        Assert.Matches("href=\"settings/enterprise-sign-in\"[^>]*>(?:.|\\n)*?Enterprise sign-in", html);
    }

    [Fact]
    public async Task Page_AsEngineer_IsDenied()
    {
        HttpClient client = await Plugin.SignedInAsync(Role.Engineer);

        HttpResponseMessage response = await client.GetAsync(PAGE, Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/access-denied", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Page_Anonymous_RedirectsToSignIn()
    {
        HttpClient client = Plugin.App.CreateClient(
            new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );

        HttpResponseMessage response = await client.GetAsync(PAGE, Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin", response.Headers.Location?.AbsolutePath);
    }

    // ------------------------------------------------------------------ the settings

    [Fact]
    public async Task Page_RendersRedirectUrlsAndEntraInfo()
    {
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(PAGE, Ct));
        string text = Whitespace().Replace(Tags().Replace(html, " "), " ");

        Assert.Contains("Sign-in method Active Directory", text);
        Assert.Contains("Sign-in method OpenID Connect", text);
        Assert.Contains("https://localhost/signin-oidc", html);
        Assert.Contains("https://localhost/signout-callback-oidc", html);
        Assert.Contains("Entra ID sends group object ids, not names.", text);
    }

    [Fact]
    public async Task Page_WithStoredSecrets_NeverRendersThem()
    {
        // Signed in first, and the directory left off, so no sign-in of this class ever asks a directory.
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);
        await Plugin.SaveActiveDirectoryAsync(
            new ActiveDirectorySettingsInput(
                false,
                "dc01.test.local",
                636,
                DirectorySecurity.Ldaps,
                "DC=test,DC=local",
                "svc",
                AD_SECRET,
                [new GroupRoleMapping("OT-Admins", Role.Admin)]
            )
        );
        await Plugin.SaveOidcAsync(
            new OidcSettingsInput(
                true,
                "Sign in",
                "https://idp.test.local",
                "client",
                OIDC_SECRET,
                "",
                "groups",
                [new GroupRoleMapping("g1", Role.Admin)]
            )
        );

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(PAGE, Ct));

        Assert.Contains("dc01.test.local", html);
        Assert.Contains("https://idp.test.local", html);
        Assert.DoesNotContain(AD_SECRET, html);
        Assert.DoesNotContain(OIDC_SECRET, html);
        Assert.Contains("unchanged", html);
    }

    // ------------------------------------------------------------------ OpenID Connect test result page

    // Stores a result in the plugin's own store; its types are the plugin's, so they are made with reflection.
    private string AddTestResult(IReadOnlyList<(string Type, string Value)> claims, Role? role, string? error = null)
    {
        object results = Plugin.GetPluginService("AndRod.Flangr.EnterpriseSignIn.Oidc.OidcTestResults");
        Type resultType = Plugin.PluginAssembly.GetType(
            "AndRod.Flangr.EnterpriseSignIn.Oidc." + nameof(OidcTestResult),
            throwOnError: true
        )!;
        object result = Activator.CreateInstance(resultType, claims, role, error)!;
        return (string)results.GetType().GetMethod(nameof(OidcTestResults.Add))!.Invoke(results, [result])!;
    }

    [Fact]
    public async Task Get_TestResultPage_WithAnError_ShowsTheErrorInsteadOfTheClaims()
    {
        string id = AddTestResult([], null, "Message contains error: 'invalid_client'");
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        string html = await client.GetStringAsync(RESULT_PAGE + id, Ct);

        Assert.Contains("The test sign-in failed", html);
        Assert.Contains("Message contains error: 'invalid_client'", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("Claims from the provider", html);
        Assert.DoesNotContain("no mapped role", html);
    }

    [Fact]
    public async Task Get_TestResultPage_AsAdmin_ShowsTheClaimsAndTheRole()
    {
        string mapped = AddTestResult([("sub", "abc-123"), ("groups", "ops")], Role.Engineer);
        string unmapped = AddTestResult([("sub", "abc-456")], null);
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        string mappedHtml = await client.GetStringAsync(RESULT_PAGE + mapped, Ct);
        string unmappedHtml = await client.GetStringAsync(RESULT_PAGE + unmapped, Ct);

        Assert.Contains("abc-123", mappedHtml);
        Assert.Contains("Engineer", mappedHtml);
        Assert.Contains("no mapped role", unmappedHtml);
    }

    [Fact]
    public async Task Get_TestResultPage_Unknown_SaysItExpired()
    {
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        string html = await client.GetStringAsync(RESULT_PAGE + "unknown", Ct);

        Assert.Contains("This test result is unknown or has expired.", html);
    }

    [Fact]
    public async Task Get_TestResultPage_AsEngineer_IsDenied()
    {
        string id = AddTestResult([("sub", "secret-sub")], Role.Viewer);
        HttpClient client = await Plugin.SignedInAsync(Role.Engineer);

        HttpResponseMessage response = await client.GetAsync(RESULT_PAGE + id, Ct);

        Assert.DoesNotContain("secret-sub", await response.Content.ReadAsStringAsync(Ct));
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
