using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using AndRod.Flangr.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Security;

public sealed partial class SignInTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private const string PASSWORD = "correct horse battery";

    private static int _nextClient;

    // A client address of its own, so the throttle counts of one test never reach another.
    private HttpClient NewClient()
    {
        HttpClient client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.1.{n / 250}.{n % 250 + 1}");
        return client;
    }

    private static string Path(HttpResponseMessage response) =>
        response.Headers.Location is { } l ? (l.IsAbsoluteUri ? l.PathAndQuery : l.OriginalString) : "";

    private static async Task<string> TokenAsync(HttpClient client, string url = "/signin")
    {
        string html = await client.GetStringAsync(url);
        Match match = TokenInput().Match(html);
        Assert.True(match.Success, "No antiforgery token in the form.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    private static async Task<HttpResponseMessage> PostSignInAsync(
        HttpClient client,
        string user,
        string password,
        string? returnUrl = null
    )
    {
        string url = returnUrl is null ? "/signin" : "/signin?returnUrl=" + Uri.EscapeDataString(returnUrl);
        string token = await TokenAsync(client, url);
        return await client.PostAsync(
            url,
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["_handler"] = "signin",
                    ["Input.UserName"] = user,
                    ["Input.Password"] = password,
                }
            )
        );
    }

    private async Task<string> NewUserAsync(Role role = Role.Viewer)
    {
        string name = "user" + Guid.NewGuid().ToString("N")[..10];
        await factory.CreateLocalUserAsync(name, PASSWORD, role);
        return name;
    }

    [Fact]
    public async Task Post_SignIn_EmptyUserName_NeverEchoesThePassword()
    {
        HttpResponseMessage response = await PostSignInAsync(NewClient(), "", "my-typed-secret");

        Assert.DoesNotContain("my-typed-secret", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Get_Home_Anonymous_RedirectsToSignIn()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith("/signin", Path(response));
    }

    [Fact]
    public async Task Get_Nodes_Anonymous_RedirectsToSignIn()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/nodes", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith("/signin", Path(response));
    }

    [Fact]
    public async Task Get_Health_Anonymous_IsNot302()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable,
            "Health answered " + response.StatusCode
        );
    }

    [Fact]
    public async Task Get_BlazorScript_Anonymous_IsNotARedirect()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/_framework/blazor.web.js", TestContext.Current.CancellationToken);

        // Not "is 200": the test host has no built copy of the framework script on disk and answers 500 for it,
        // but what matters here is that the sign-in does not stand in front of it.
        Assert.NotEqual(HttpStatusCode.Found, response.StatusCode);
    }

    [Theory]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("%2F%2Fevil.example", "/")]
    [InlineData("/\t/evil.example", "/")]
    [InlineData("\\\\evil.example", "/")]
    [InlineData("/nodes?x=1", "/nodes?x=1")]
    public async Task Post_SignIn_ReturnUrl_IsOnlyFollowedWhenLocal(string returnUrl, string expected)
    {
        string user = await NewUserAsync();

        HttpResponseMessage response = await PostSignInAsync(NewClient(), user, PASSWORD, returnUrl);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(expected, Path(response));
    }

    [Fact]
    public async Task Post_SignOut_WithToken_RedirectsToSignIn_AndExpiresTheCookie()
    {
        string user = await NewUserAsync();
        HttpClient client = NewClient();
        await PostSignInAsync(client, user, PASSWORD);
        string html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        string token = WebUtility.HtmlDecode(TokenInput().Match(html).Groups[1].Value);

        HttpResponseMessage response = await client.PostAsync(
            "/account/signout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin", Path(response));
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flangr.auth=")).ToLowerInvariant();
        Assert.Contains("expires=thu, 01 jan 1970", cookie);
    }

    [Fact]
    public async Task Get_Expired_RedirectsToSignInWithTheFlag()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/account/expired", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin?expired=1", Path(response));
    }

    [Fact]
    public async Task Get_SignIn_Anonymous_Is200()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/signin", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Post_SignIn_CorrectLocalPassword_SetsTheCookie_AndRedirectsHome()
    {
        string user = await NewUserAsync();

        HttpResponseMessage response = await PostSignInAsync(NewClient(), user, PASSWORD);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/", Path(response));
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flangr.auth=")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=lax", cookie);
    }

    [Fact]
    public async Task Post_SignIn_ExternalReturnUrl_RedirectsHome()
    {
        string user = await NewUserAsync();

        HttpResponseMessage response = await PostSignInAsync(NewClient(), user, PASSWORD, "https://evil.example/");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/", Path(response));
    }

    [Fact]
    public async Task Post_SignIn_WrongPassword_ShowsTheGenericMessage()
    {
        string user = await NewUserAsync();

        HttpResponseMessage response = await PostSignInAsync(NewClient(), user, "not the password!!");
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("User name or password is wrong.", html);
        Assert.DoesNotContain("not the password!!", html);
        Assert.DoesNotContain(response.Headers, h => h.Key == "Set-Cookie");
    }

    [Fact]
    public async Task Post_SignIn_EleventhAttemptForOneName_Is429()
    {
        HttpClient client = NewClient();
        string user = "throttled" + Guid.NewGuid().ToString("N")[..8];

        for (int i = 0; i < 10; i++)
        {
            HttpResponseMessage attempt = await PostSignInAsync(client, user, "wrong password " + i);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, attempt.StatusCode);
        }

        HttpResponseMessage eleventh = await PostSignInAsync(client, user, "wrong password 11");

        Assert.Equal(HttpStatusCode.TooManyRequests, eleventh.StatusCode);
        Assert.Contains("Too many attempts. Wait a few minutes.", await eleventh.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Get_Home_WithCookie_Is200()
    {
        string user = await NewUserAsync();
        HttpClient client = NewClient();
        await PostSignInAsync(client, user, PASSWORD);

        HttpResponseMessage response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Post_SignOut_WithoutAntiforgeryToken_IsRejected()
    {
        HttpResponseMessage response = await NewClient().PostAsync("/account/signout", new FormUrlEncodedContent([]), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_SignOut_EndsTheSessionForEveryCopyOfTheCookie()
    {
        string user = await NewUserAsync();
        HttpClient tab = NewClient();
        HttpResponseMessage signedIn = await PostSignInAsync(tab, user, PASSWORD);
        Assert.Equal(HttpStatusCode.Found, signedIn.StatusCode);
        // What a second tab, or anyone who copied the cookie, sends.
        string cookie = string.Join(
            "; ",
            signedIn.Headers.GetValues("Set-Cookie").Where(c => c.StartsWith("flangr.auth")).Select(c => c.Split(';')[0])
        );
        HttpClient copy = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
                BaseAddress = new Uri("https://localhost"),
            }
        );
        copy.DefaultRequestHeaders.Add("Cookie", cookie);
        CancellationToken ct = TestContext.Current.CancellationToken;
        Assert.Equal(HttpStatusCode.OK, (await copy.GetAsync("/", ct)).StatusCode);

        string html = await tab.GetStringAsync("/", ct);
        string token = WebUtility.HtmlDecode(TokenInput().Match(html).Groups[1].Value);
        HttpResponseMessage signedOut = await tab.PostAsync(
            "/account/signout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }),
            ct
        );
        Assert.Equal(HttpStatusCode.Found, signedOut.StatusCode);

        for (int i = 0; i < 2; i++) // the first rejection must not leave a fresh session behind
        {
            HttpResponseMessage replay = await copy.GetAsync("/", ct);
            Assert.Equal(HttpStatusCode.Found, replay.StatusCode);
            Assert.Equal("/signin", replay.Headers.Location!.AbsolutePath);
        }
    }

    [Fact]
    public async Task SignInPage_NoPlugins_ShowsOnlyPasswordForm()
    {
        HttpClient client = NewClient();

        string html = await client.GetStringAsync("/signin", TestContext.Current.CancellationToken);

        Assert.Contains("name=\"Input.Password\"", html);
        Assert.DoesNotContain("Sign in with", html);
        Assert.DoesNotContain("/account/oidc", html);
        // The old OIDC challenge endpoint is gone: it is answered like any unknown address, not sent to a provider.
        HttpResponseMessage oidc = await client.GetAsync("/account/oidc", TestContext.Current.CancellationToken);
        HttpResponseMessage unknown = await client.GetAsync("/account/no-such-page", TestContext.Current.CancellationToken);
        Assert.Equal(unknown.StatusCode, oidc.StatusCode);
        Assert.Equal(
            unknown.Headers.Location?.GetLeftPart(UriPartial.Path),
            oidc.Headers.Location?.GetLeftPart(UriPartial.Path)
        );
    }

    [Fact]
    public async Task ExternalError_ShowsGenericMessage()
    {
        string html = await NewClient().GetStringAsync("/signin?error=external", TestContext.Current.CancellationToken);

        Assert.Contains("Sign-in with your identity provider failed or your account has no access.", html);
    }

    [Fact]
    public async Task ThrowingSignInButton_PageStillRenders()
    {
        using WebApplicationFactory<Program> app = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(services =>
            {
                services.AddSignInButton<ThrowingButton>();
                services.AddSignInButton<WorkingButton>();
            })
        );
        HttpClient client = app.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, "10.1.250.200");

        HttpResponseMessage response = await client.GetAsync("/signin", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("name=\"Input.Password\"", html);
        Assert.Contains("id=\"working-button\"", html); // the other buttons are not affected
        Assert.DoesNotContain("button broke", html);
    }

    /// <summary>A sign-in button that renders.</summary>
    private sealed class WorkingButton : IComponent
    {
        private RenderHandle _handle;

        public void Attach(RenderHandle renderHandle) => _handle = renderHandle;

        public Task SetParametersAsync(ParameterView parameters)
        {
            _handle.Render(builder =>
            {
                builder.OpenElement(0, "span");
                builder.AddAttribute(1, "id", "working-button");
                builder.CloseElement();
            });
            return Task.CompletedTask;
        }
    }

    /// <summary>A sign-in button whose render fails.</summary>
    private sealed class ThrowingButton : IComponent
    {
        public void Attach(RenderHandle renderHandle) { }

        public Task SetParametersAsync(ParameterView parameters) => throw new InvalidOperationException("button broke");
    }
}
