using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Security;

/// <summary>Each test has an application of its own, because the first start happens only once per database.</summary>
public sealed partial class FirstStartTests
{
    private const string PASSWORD = "correct horse battery";

    private static HttpClient NewClient(AppFactory factory, string ip = "10.2.0.1")
    {
        HttpClient client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, ip);
        return client;
    }

    private static async Task<string> TokenAsync(HttpClient client)
    {
        string html = await client.GetStringAsync("/first-start", TestContext.Current.CancellationToken);
        Match match = TokenInput().Match(html);
        Assert.True(match.Success, "No antiforgery token in the form.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string form, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await TokenAsync(client);
        fields["_handler"] = form;
        return await client.PostAsync("/first-start", new FormUrlEncodedContent(fields));
    }

    private static Task<HttpResponseMessage> PostCodeAsync(HttpClient client, string code) =>
        PostAsync(client, "code", new() { ["Code.SetupCode"] = code });

    /// <summary>The code is only logged when created, so the test renews it to learn it.</summary>
    private static Task<string> ReadCodeAsync(AppFactory factory) =>
        factory.Services.GetRequiredService<SetupCodeStore>().RenewAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Get_FirstStart_WhenAnAdminExists_Is404()
    {
        using AppFactory factory = new();
        await factory.CreateLocalUserAsync("boss", PASSWORD, Role.Admin);
        await factory.Services.GetRequiredService<SetupCodeStore>().EnsureAsync(TestContext.Current.CancellationToken);

        HttpResponseMessage response = await NewClient(factory).GetAsync("/first-start", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_FirstStart_WrongCode_StaysOnStepOne_WithMessage()
    {
        using AppFactory factory = new();

        HttpResponseMessage response = await PostCodeAsync(NewClient(factory), "AAAAA-BBBBB");
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The setup code is wrong.", html);
        Assert.Contains("Code.SetupCode", html);
        Assert.DoesNotContain("Account.UserName", html);
    }

    [Fact]
    public async Task Post_FirstStart_RightCode_ShowsStepTwo()
    {
        using AppFactory factory = new();

        HttpResponseMessage response = await PostCodeAsync(NewClient(factory), await ReadCodeAsync(factory));
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Account.UserName", html);
    }

    [Fact]
    public async Task Post_FirstStart_SixthCodeAttempt_Is429()
    {
        using AppFactory factory = new();
        HttpClient client = NewClient(factory);

        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await PostCodeAsync(client, "AAAAA-BBBBB")).StatusCode);
        }

        HttpResponseMessage sixth = await PostCodeAsync(client, "AAAAA-BBBBB");

        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Contains("Too many attempts", await sixth.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Post_FirstStart_WeakPassword_ShowsErrors_AndNeverRefillsPasswords()
    {
        using AppFactory factory = new();
        HttpClient client = NewClient(factory);

        HttpResponseMessage response = await PostAsync(
            client,
            "account",
            new()
            {
                ["Account.SetupCode"] = await ReadCodeAsync(factory),
                ["Account.UserName"] = "boss",
                ["Account.DisplayName"] = "The Boss",
                ["Account.Password"] = "x",
                ["Account.RepeatPassword"] = "x",
            }
        );
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Account.UserName", html);
        Assert.Contains("mud-alert", html);
        Assert.DoesNotContain("value=\"x\"", html);
    }

    private static Dictionary<string, string> AccountFields(string code, string password = PASSWORD, string repeat = PASSWORD) =>
        new()
        {
            ["Account.SetupCode"] = code,
            ["Account.UserName"] = "boss",
            ["Account.DisplayName"] = "The Boss",
            ["Account.Password"] = password,
            ["Account.RepeatPassword"] = repeat,
        };

    [Fact]
    public async Task Post_FirstStart_MismatchedRepeat_NeverEchoesPasswords()
    {
        using AppFactory factory = new();

        HttpResponseMessage response = await PostAsync(
            NewClient(factory),
            "account",
            AccountFields(await ReadCodeAsync(factory), "first-secret-pw", "other-secret-pw")
        );
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("The passwords do not match.", html);
        Assert.DoesNotContain("first-secret-pw", html);
        Assert.DoesNotContain("other-secret-pw", html);
    }

    [Fact]
    public async Task Post_FirstStart_Step2WrongCode_GoesBackToStepOne_WithMessage()
    {
        using AppFactory factory = new();

        HttpResponseMessage response = await PostAsync(NewClient(factory), "account", AccountFields("AAAAA-BBBBB"));
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The setup code is wrong.", html);
        Assert.Contains("Code.SetupCode", html);
        Assert.DoesNotContain("Account.UserName", html);
    }

    [Fact]
    public async Task Post_FirstStart_Step2Throttled_Is429()
    {
        using AppFactory factory = new();
        HttpClient client = NewClient(factory);
        string code = await ReadCodeAsync(factory);

        for (int i = 0; i < 5; i++)
        {
            await PostCodeAsync(client, "AAAAA-BBBBB");
        }

        HttpResponseMessage response = await PostAsync(client, "account", AccountFields(code));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Post_FirstStart_FullFlow_CreatesAdmin_SignsIn_AndThePageIsThen404()
    {
        using AppFactory factory = new();
        HttpClient client = NewClient(factory);
        string code = await ReadCodeAsync(factory);

        HttpResponseMessage step2 = await PostCodeAsync(client, code);
        Assert.Contains("Account.UserName", await step2.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        HttpResponseMessage created = await PostAsync(
            client,
            "account",
            new()
            {
                ["Account.SetupCode"] = code,
                ["Account.UserName"] = "boss",
                ["Account.DisplayName"] = "The Boss",
                ["Account.Password"] = PASSWORD,
                ["Account.RepeatPassword"] = PASSWORD,
            }
        );

        Assert.True(created.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther, created.StatusCode.ToString());
        Assert.Equal("/", created.Headers.Location?.AbsolutePath);
        HttpResponseMessage home = await client.GetAsync("/", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains("The Boss", await home.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/first-start", TestContext.Current.CancellationToken)).StatusCode);
    }
}
