using System.Net;
using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.Web.Security;
using AndRod.Flangr.Web.Testing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;

/// <summary>
/// The installed plugin's OpenID Connect sign-in. The handler's events are the plugin's code,
/// reached through the options the plugin built; test results are read from the plugin's store.
/// </summary>
public sealed class OidcSignInTests(OidcPluginFixture fixture) : IClassFixture<OidcPluginFixture>
{
    private const string AUTHORITY = "https://idp-a.test";

    private static int _nextClient;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EnterprisePluginFixture Plugin => fixture.Plugin;

    private IServiceProvider Services => Plugin.App.Services;

    private static OidcSettingsInput On(string authority = AUTHORITY) =>
        new(
            true,
            "Contoso ID",
            authority,
            "client-1",
            "client-secret-1",
            "email offline_access",
            "groups",
            [new GroupRoleMapping("ops", Role.Engineer), new GroupRoleMapping("admins", Role.Admin)]
        );

    private static OidcSettingsInput ConfiguredButOff() => On() with { Enabled = false };

    // Nothing filled in; a secret is given only because a stored one cannot be kept for another authority.
    private static OidcSettingsInput Off() => new(false, "", "", "", "unused-secret", "", "groups", []);

    private OpenIdConnectOptions Options() =>
        Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OidcSetup.SCHEME);

    private HttpClient NewClient()
    {
        HttpClient client = Plugin.App.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.13.{n / 250}.{n % 250 + 1}");
        return client;
    }

    private static string Path(HttpResponseMessage response) =>
        response.Headers.Location is { } l ? (l.IsAbsoluteUri ? l.PathAndQuery : l.OriginalString) : "";

    private (DefaultHttpContext Http, IServiceScope Scope) NewHttpContext()
    {
        IServiceScope scope = Services.CreateScope();
        return (new DefaultHttpContext { RequestServices = scope.ServiceProvider }, scope);
    }

    private static AuthenticationScheme Scheme => new(OidcSetup.SCHEME, null, typeof(OpenIdConnectHandler));

    private static ClaimsPrincipal IdpPrincipal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "idp"));

    private static AuthenticationProperties TestRun()
    {
        AuthenticationProperties properties = new();
        properties.Items[OidcSetup.TEST_ITEM] = "1";
        return properties;
    }

    // The plugin's handler for the provider's answer, as the options carry it.
    private async Task<TokenValidatedContext> ValidateTokenAsync(
        HttpContext http,
        ClaimsPrincipal external,
        AuthenticationProperties? properties = null
    )
    {
        OpenIdConnectOptions options = Options();
        TokenValidatedContext context = new(http, Scheme, options, external, properties ?? new AuthenticationProperties());
        await options.Events.TokenValidated(context);
        return context;
    }

    private async Task<RemoteFailureContext> FailRemotelyAsync(
        HttpContext http,
        string message,
        AuthenticationProperties? properties = null
    )
    {
        OpenIdConnectOptions options = Options();
        RemoteFailureContext context = new(http, Scheme, options, new AuthenticationFailureException(message))
        {
            Properties = properties,
        };
        await options.Events.RemoteFailure(context);
        return context;
    }

    [Fact]
    public async Task Options_WhenDisabled_ValidateWithoutNetwork()
    {
        await Plugin.SaveOidcAsync(Off());

        OpenIdConnectOptions options = Options();

        Assert.False(string.IsNullOrEmpty(options.ClientId));
        Assert.NotNull(options.Configuration);
    }

    [Fact]
    public async Task Options_WhenOn_MapTheSettings()
    {
        await Plugin.SaveOidcAsync(On());

        OpenIdConnectOptions options = Options();

        Assert.Equal(AUTHORITY, options.Authority);
        Assert.Equal("client-1", options.ClientId);
        Assert.Equal("client-secret-1", options.ClientSecret);
        Assert.Equal("code", options.ResponseType);
        Assert.True(options.UsePkce);
        Assert.False(options.SaveTokens);
        Assert.False(options.MapInboundClaims);
        Assert.Equal(["openid", "profile", "email", "offline_access"], options.Scope);
        Assert.Equal("/signin-oidc", options.CallbackPath);
        Assert.Equal("/signout-callback-oidc", options.SignedOutCallbackPath);
        Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, options.SignInScheme);
    }

    [Fact]
    public async Task Options_AfterSettingsSaved_UseTheNewAuthority()
    {
        await Plugin.SaveOidcAsync(On("https://idp-a.test"));
        Assert.Equal("https://idp-a.test", Options().Authority);

        await Plugin.SaveOidcAsync(On("https://idp-b.test"));

        Assert.Equal("https://idp-b.test", Options().Authority);
    }

    [Fact]
    public async Task Options_WhenOffButConfigured_UseTheSavedSettings()
    {
        await Plugin.SaveOidcAsync(ConfiguredButOff());

        OpenIdConnectOptions options = Options();

        Assert.Equal(AUTHORITY, options.Authority);
        Assert.Equal("client-1", options.ClientId);
    }

    [Fact]
    public async Task Get_AccountOidc_WhenOff_Is404()
    {
        await Plugin.SaveOidcAsync(Off());

        HttpResponseMessage response = await NewClient().GetAsync("/account/oidc?returnUrl=%2F", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_AccountOidc_WhenOffButConfigured_Is404()
    {
        await Plugin.SaveOidcAsync(ConfiguredButOff());

        HttpResponseMessage response = await NewClient().GetAsync("/account/oidc?returnUrl=%2F", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_AccountOidc_WhenOn_RedirectsToTheAuthority()
    {
        await Plugin.SaveOidcAsync(On());

        HttpResponseMessage response = await NewClient().GetAsync("/account/oidc?returnUrl=%2Fnodes", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        string location = response.Headers.Location!.ToString();
        Assert.StartsWith(AUTHORITY + "/authorize?", location);
        Dictionary<string, StringValues> query = QueryHelpers.ParseQuery(response.Headers.Location.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("client-1", query["client_id"]);
        Assert.True(query.ContainsKey("code_challenge"));
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("https://localhost/signin-oidc", query["redirect_uri"]);
    }

    [Theory]
    [InlineData("https://evil.example", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("", "/")]
    [InlineData("/nodes?x=1", "/nodes?x=1")]
    public async Task Get_AccountOidc_ReturnUrl_IsOnlyKeptWhenLocal(string returnUrl, string expected)
    {
        await Plugin.SaveOidcAsync(On());

        HttpResponseMessage response = await NewClient()
            .GetAsync("/account/oidc?returnUrl=" + Uri.EscapeDataString(returnUrl), Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        string state = QueryHelpers.ParseQuery(response.Headers.Location!.Query)["state"]!;
        AuthenticationProperties properties = Options().StateDataFormat.Unprotect(state)!;
        Assert.Equal(expected, properties.RedirectUri);
        Assert.False(properties.Items.ContainsKey(OidcSetup.TEST_ITEM));
    }

    [Fact]
    public async Task Get_SignIn_ShowsTheOidcButtonOnlyWhenOn()
    {
        await Plugin.SaveOidcAsync(ConfiguredButOff());
        string off = await NewClient().GetStringAsync("/signin", Ct);

        await Plugin.SaveOidcAsync(On());
        string on = await NewClient().GetStringAsync("/signin", Ct);

        Assert.DoesNotContain("/account/oidc", off);
        Assert.Contains("/account/oidc", on);
        Assert.Contains("Sign in with Contoso ID", on);
    }

    [Fact]
    public async Task Get_SignIn_BlankDisplayName_NamesTheIdentityProviderGenerically()
    {
        await Plugin.SaveOidcAsync(On() with { DisplayName = "" });

        string html = await NewClient().GetStringAsync("/signin", Ct);

        Assert.Contains("Sign in with your identity provider", html);
    }

    [Fact]
    public async Task Get_OidcTest_Anonymous_RedirectsToSignIn()
    {
        await Plugin.SaveOidcAsync(On());

        HttpResponseMessage response = await NewClient().GetAsync("/account/oidc/test", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith("/signin", Path(response));
    }

    [Fact]
    public async Task Get_OidcTest_AsEngineer_IsDenied()
    {
        await Plugin.SaveOidcAsync(On());
        HttpClient client = await Plugin.SignedInAsync(Role.Engineer);

        HttpResponseMessage response = await client.GetAsync("/account/oidc/test", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith("/access-denied", Path(response));
    }

    [Fact]
    public async Task Get_OidcTest_AsAdmin_ChallengesWithTheTestMark()
    {
        await Plugin.SaveOidcAsync(On());
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/account/oidc/test", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith(AUTHORITY + "/authorize?", response.Headers.Location!.ToString());
        string state = QueryHelpers.ParseQuery(response.Headers.Location.Query)["state"]!;
        Assert.Equal("1", Options().StateDataFormat.Unprotect(state)!.Items[OidcSetup.TEST_ITEM]);
    }

    [Fact]
    public async Task Get_OidcTest_AsAdmin_WhenOffButConfigured_Challenges()
    {
        await Plugin.SaveOidcAsync(ConfiguredButOff());
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/account/oidc/test", Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith(AUTHORITY + "/authorize?", response.Headers.Location!.ToString());
        string state = QueryHelpers.ParseQuery(response.Headers.Location.Query)["state"]!;
        Assert.Equal("1", Options().StateDataFormat.Unprotect(state)!.Items[OidcSetup.TEST_ITEM]);
    }

    [Fact]
    public async Task Get_OidcTest_AsAdmin_WhenIncomplete_Is400WithAReason()
    {
        await Plugin.SaveOidcAsync(Off());
        HttpClient client = await Plugin.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/account/oidc/test", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "OpenID Connect settings are incomplete (authority and client id are required).",
            await response.Content.ReadAsStringAsync(Ct)
        );
    }

    [Fact]
    public async Task TokenValidated_MappedGroup_StartsTheSession()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext context = await ValidateTokenAsync(
                http,
                IdpPrincipal(
                    ("sub", "abc-123"),
                    ("preferred_username", "jane@contoso"),
                    ("name", "Jane Doe"),
                    ("groups", "ops"),
                    ("groups", "admins")
                )
            );

            Assert.Null(context.Result);
            Assert.Equal(
                new CurrentUser(
                    "oidc:abc-123",
                    "jane@contoso",
                    "Jane Doe",
                    EnterpriseSignInMethods.OpenIdConnect,
                    Role.Admin
                ),
                SessionClaims.ToCurrentUser(context.Principal!)
            );
            Assert.Equal(
                CookieAuthenticationDefaults.AuthenticationScheme,
                context.Principal!.Identity!.AuthenticationType
            );
        }
    }

    // The session comes from the core's ISessionStarter, so it is active at once and the plugin's check accepts it.
    [Fact]
    public async Task Callback_Success_SessionIsValid()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext context = await ValidateTokenAsync(
                http,
                IdpPrincipal(("sub", "abc-123"), ("groups", "ops"))
            );

            Assert.True(
                await Services.GetRequiredService<SessionValidator>().IsValidAsync(context.Principal!, Ct)
            );
        }
    }

    [Fact]
    public async Task Callback_Success_RevokedSession_IsInvalid()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            ClaimsPrincipal principal = (
                await ValidateTokenAsync(http, IdpPrincipal(("sub", "abc-123"), ("groups", "ops")))
            ).Principal!;

            Services.GetRequiredService<SessionActivity>().Revoke(principal.FindFirstValue(SessionClaims.SESSION_ID)!);

            Assert.False(await Services.GetRequiredService<SessionValidator>().IsValidAsync(principal, Ct));
        }
    }

    [Fact]
    public async Task TokenValidated_OnlySubject_UsesItForTheNames()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext context = await ValidateTokenAsync(http, IdpPrincipal(("sub", "s-9"), ("groups", "OPS")));

            Assert.Equal(
                new CurrentUser("oidc:s-9", "s-9", "s-9", EnterpriseSignInMethods.OpenIdConnect, Role.Engineer),
                SessionClaims.ToCurrentUser(context.Principal!)
            );
        }
    }

    [Fact]
    public async Task TokenValidated_NoMappedGroup_Fails()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext context = await ValidateTokenAsync(
                http,
                IdpPrincipal(("sub", "abc"), ("groups", "nobody"))
            );

            Assert.NotNull(context.Result?.Failure);
            Assert.Equal("no mapped group", context.Result.Failure.Message);
        }
    }

    [Fact]
    public async Task TokenValidated_WhenOff_NormalSignInFails_ButTestRunWorks()
    {
        await Plugin.SaveOidcAsync(ConfiguredButOff());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext normal = await ValidateTokenAsync(
                http,
                IdpPrincipal(("sub", "abc"), ("groups", "admins"))
            );
            TokenValidatedContext test = await ValidateTokenAsync(
                http,
                IdpPrincipal(("sub", "abc"), ("groups", "admins")),
                TestRun()
            );

            Assert.NotNull(normal.Result?.Failure);
            Assert.Null(normal.Result.Principal);
            Assert.True(test.Result!.Handled);
            Assert.StartsWith("/settings/sign-in/oidc-test/", http.Response.Headers.Location.ToString());
        }
    }

    [Fact]
    public async Task TokenValidated_TestRun_StoresTheResult_AndSignsNobodyIn()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            TokenValidatedContext context = await ValidateTokenAsync(
                http,
                IdpPrincipal(("sub", "abc"), ("groups", "nobody")),
                TestRun()
            );

            Assert.True(context.Result!.Handled);
            Assert.Null(context.Result.Principal);
            string location = http.Response.Headers.Location.ToString();
            Assert.StartsWith("/settings/sign-in/oidc-test/", location);
            TestResult result = StoredResult(location);
            Assert.Null(result.Role);
            Assert.Null(result.Error);
            Assert.Contains(("groups", "nobody"), result.Claims);
        }
    }

    [Fact]
    public async Task TokenValidated_TestRun_MappedGroup_StoresTheRole()
    {
        await Plugin.SaveOidcAsync(On());
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            await ValidateTokenAsync(http, IdpPrincipal(("sub", "abc-123"), ("groups", "ops")), TestRun());

            Assert.Equal(Role.Engineer, StoredResult(http.Response.Headers.Location.ToString()).Role);
        }
    }

    [Fact]
    public async Task RemoteFailure_TestRun_StoresTheFailure()
    {
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            RemoteFailureContext context = await FailRemotelyAsync(
                http,
                "Message contains error: 'invalid_client'",
                TestRun()
            );

            Assert.True(context.Result!.Handled);
            string location = http.Response.Headers.Location.ToString();
            Assert.StartsWith("/settings/sign-in/oidc-test/", location);
            TestResult result = StoredResult(location);
            Assert.Equal("Message contains error: 'invalid_client'", result.Error);
            Assert.Null(result.Role);
            Assert.Empty(result.Claims);
        }
    }

    [Fact]
    public async Task RemoteFailure_RedirectsToTheExternalError()
    {
        (DefaultHttpContext http, IServiceScope scope) = NewHttpContext();
        using (scope)
        {
            RemoteFailureContext context = await FailRemotelyAsync(http, "no mapped group");

            Assert.True(context.Result!.Handled);
            Assert.Equal("/signin?error=external", http.Response.Headers.Location.ToString());
        }
    }

    // A real callback the handler cannot use (its state is not ours) ends on the sign-in page with the external copy.
    [Fact]
    public async Task Callback_Failure_RedirectsToExternalError()
    {
        await Plugin.SaveOidcAsync(On());
        HttpClient client = NewClient();

        HttpResponseMessage response = await client.GetAsync("/signin-oidc?code=abc&state=not-ours", Ct);
        string signIn = await client.GetStringAsync(Path(response), Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin?error=external", Path(response));
        Assert.Contains("Sign-in with your identity provider failed or your account has no access.", signIn);
    }

    private sealed record TestResult(IReadOnlyList<(string Type, string Value)> Claims, Role? Role, string? Error);

    // The test result the plugin stored for the result page at location; its types are the plugin's own, so it is
    // read with reflection.
    private TestResult StoredResult(string location)
    {
        object results = Plugin.GetPluginService("AndRod.Flangr.EnterpriseSignIn.Oidc.OidcTestResults");
        object result =
            results.GetType().GetMethod(nameof(OidcTestResults.Get))!.Invoke(results, [location.Split('/').Last()])
            ?? throw new InvalidOperationException("No test result is stored for " + location);
        object? Read(string name) => result.GetType().GetProperty(name)!.GetValue(result);
        return new TestResult(
            (IReadOnlyList<(string, string)>)Read(nameof(OidcTestResult.Claims))!,
            (Role?)Read(nameof(OidcTestResult.Role)),
            (string?)Read(nameof(OidcTestResult.Error))
        );
    }
}
