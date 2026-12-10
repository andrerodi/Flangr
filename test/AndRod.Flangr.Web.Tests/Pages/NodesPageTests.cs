using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AndRod.Flangr.Web.Tests.Pages;

public sealed partial class NodesPageTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private const string PASSWORD = "correct horse battery";

    private static int _nextClient;

    private async Task<HttpClient> SignedInAsync(Role role)
    {
        HttpClient client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.3.{n / 250}.{n % 250 + 1}");

        string name = "nodes" + Guid.NewGuid().ToString("N")[..10];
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
    public async Task Get_Nodes_AddButtonsShowOnlyToEngineers()
    {
        string viewer = await (await SignedInAsync(Role.Viewer)).GetStringAsync("/nodes", TestContext.Current.CancellationToken);
        string engineer = await (await SignedInAsync(Role.Engineer)).GetStringAsync("/nodes", TestContext.Current.CancellationToken);

        Assert.Contains("flow-add route", engineer);
        Assert.DoesNotContain("flow-add", viewer);
        // The health check is for every role.
        Assert.Contains("Fit to screen", viewer);
    }
}
