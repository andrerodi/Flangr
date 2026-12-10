using AndRod.Flangr.Web.Tests.Setup;
using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AndRod.Flangr.Web.Tests.Security;

public sealed partial class SessionExpiryTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private const string PASSWORD = "correct horse battery";

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    private async Task<HttpClient> SignedInClientAsync()
    {
        string name = "user" + Guid.NewGuid().ToString("N")[..10];
        await factory.CreateLocalUserAsync(name, PASSWORD, Role.Viewer);
        HttpClient client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, "10.9.0.1");
        string html = await client.GetStringAsync("/signin", TestContext.Current.CancellationToken);
        string token = WebUtility.HtmlDecode(TokenInput().Match(html).Groups[1].Value);
        HttpResponseMessage response = await client.PostAsync(
            "/signin",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["_handler"] = "signin",
                    ["Input.UserName"] = name,
                    ["Input.Password"] = PASSWORD,
                }
            )
        );
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        return client;
    }

    [Fact]
    public async Task Get_Home_AfterTheIdleLimit_RedirectsToSignIn_AndClearsTheCookie()
    {
        Limits.Set(factory, SessionLimits.Default);
        HttpClient client = await SignedInClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/", TestContext.Current.CancellationToken)).StatusCode);

        factory.Time.Advance(TimeSpan.FromHours(9));
        HttpResponseMessage response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin", response.Headers.Location!.AbsolutePath);
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flangr.auth=")).ToLowerInvariant();
        Assert.Contains("expires=thu, 01 jan 1970", cookie);
    }

    [Fact]
    public async Task Get_Home_CircuitTrafficDoesNotKeepTheSessionAlive()
    {
        Limits.Set(factory, SessionLimits.Default);
        HttpClient client = await SignedInClientAsync();

        factory.Time.Advance(TimeSpan.FromHours(5));
        await client.GetAsync("/_blazor/negotiate?negotiateVersion=1", TestContext.Current.CancellationToken); // any status; it must not count as activity
        factory.Time.Advance(TimeSpan.FromHours(4));
        HttpResponseMessage response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/signin", response.Headers.Location!.AbsolutePath);
    }
}
