using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AndRod.Flangr.Web.Tests.Pages;

public sealed partial class UsersPageTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private const string PASSWORD = "correct horse battery";

    private static int _nextClient;

    private async Task<HttpClient> SignedInAsync(Role role)
    {
        HttpClient client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.2.{n / 250}.{n % 250 + 1}");

        string name = "page" + Guid.NewGuid().ToString("N")[..10];
        await factory.CreateLocalUserAsync(name, PASSWORD, role);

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

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    [Fact]
    public async Task Get_Users_AsEngineer_IsNotTheUsersPage()
    {
        HttpClient client = await SignedInAsync(Role.Engineer);

        HttpResponseMessage response = await client.GetAsync("/settings/users", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/access-denied", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Get_Users_AsAdmin_RendersTheUsersPage()
    {
        HttpClient client = await SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/users", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<title>Users · Flangr</title>", WebUtility.HtmlDecode(body));
        Assert.Contains("New user", body);
    }

    [Fact]
    public async Task Get_Home_NavShowsSettingsOnlyToAdmins()
    {
        string admin = await (await SignedInAsync(Role.Admin)).GetStringAsync("/", TestContext.Current.CancellationToken);
        string engineer = await (await SignedInAsync(Role.Engineer)).GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("settings/users", admin);
        Assert.DoesNotContain("settings/users", engineer);
    }
}
