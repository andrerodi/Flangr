using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Text.RegularExpressions;
using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AndRod.Flangr.Web.Tests.Pages;

/// <summary>
/// The application with a license state the tests set, on a clock moved to <see cref="Today"/>, so the page can be
/// shown for any license without signing one with the product key.
/// </summary>
public sealed class StubbedLicenseApp : IDisposable
{
    public static readonly DateOnly Today = new(2028, 2, 1);

    private readonly AppFactory _factory = new();

    public StubbedLicenseApp()
    {
        _factory.Time.Advance(Today.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) - DateTime.UtcNow);
        App = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILicense>();
                services.AddSingleton<ILicense>(License);
            })
        );
    }

    public WebApplicationFactory<Program> App { get; }

    public StubLicense License { get; } = new();

    public void Dispose() => _factory.Dispose();

    /// <summary>Answers whatever <see cref="Info"/> is set to.</summary>
    public sealed class StubLicense : ILicense
    {
        public LicenseInfo Info { get; set; } = LicenseInfo.None(InstallationId.New());

        public Task<LicenseInfo> GetAsync(CancellationToken ct) => Task.FromResult(Info);

        public void Invalidate() { }
    }
}

public sealed partial class LicensePageTests(AppFactory factory, StubbedLicenseApp stubbed)
    : IClassFixture<AppFactory>,
        IClassFixture<StubbedLicenseApp>
{
    private const string PASSWORD = "correct horse battery";

    private static int _nextClient;

    private Task<HttpClient> SignedInAsync(Role role) => SignedInAsync(factory, role);

    private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> app, Role role)
    {
        HttpClient client = app.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.4.{n / 250}.{n % 250 + 1}");

        string name = "lic" + Guid.NewGuid().ToString("N")[..10];
        using (IServiceScope scope = app.Services.CreateScope())
        {
            UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
            IdentityResult created = await users.CreateAsync(
                new LocalUser { UserName = name, DisplayName = name + " Display", Role = role },
                PASSWORD
            );
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Code)));
        }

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
    public void Start_CreatesTheInstallationBeforeTheServerStarts()
    {
        // Hosted services start in order; the license state only reads the installation, so it must exist first.
        List<string> started = [.. factory.Services.GetServices<IHostedService>().Select(s => s.GetType().Name)];

        Assert.True(
            started.IndexOf("InstallationHousekeeping") is >= 0 and var housekeeping
                && housekeeping < started.IndexOf("GenericWebHostService"),
            string.Join(", ", started)
        );
    }

    [Fact]
    public async Task Get_License_AsEngineer_IsNotTheLicensePage()
    {
        HttpClient client = await SignedInAsync(Role.Engineer);

        HttpResponseMessage response = await client.GetAsync("/settings/license", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/access-denied", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task ShowsFreeCardWithoutLicense()
    {
        HttpClient client = await SignedInAsync(Role.Admin);
        InstallationId installation = (await factory.Services.GetRequiredService<ILicense>().GetAsync(CancellationToken.None)).InstallationId;

        HttpResponseMessage response = await client.GetAsync("/settings/license", TestContext.Current.CancellationToken);
        string body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<title>License · Flangr</title>", body);
        Assert.Contains("This gateway is free and unlimited. A Pro license adds the Pro features below.", body);
        Assert.Contains("Enterprise sign-in (Active Directory and SSO)", body);
        Assert.Contains("Not in license", body);
        Assert.Contains("Coming later", body);
        Assert.DoesNotContain("Unlocked", body);
        Assert.DoesNotContain("mud-alert-text-error", body);
        Assert.DoesNotContain("mud-alert-text-warning", body);
        Assert.Contains(installation.Value.ToString(), body);
        Assert.Contains("Upload license file", body);
    }

    private async Task<string> StubbedPageAsync(LicenseInfo info)
    {
        stubbed.License.Info = info;
        HttpClient client = await SignedInAsync(stubbed.App, Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/license", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static LicenseInfo Licensed(LicenseStatus status, DateOnly updatesUntil, params string[] features) =>
        new(
            status,
            "ACME GmbH",
            updatesUntil,
            features.ToHashSet(),
            InstallationId.New(),
            status == LicenseStatus.Valid ? null : "The license was made for another installation."
        );

    [Fact]
    public async Task ShowsUnlockedFeature()
    {
        string body = await StubbedPageAsync(
            Licensed(LicenseStatus.Valid, new DateOnly(2028, 12, 31), LicenseFeatures.EnterpriseSignIn)
        );

        Assert.Contains("ACME GmbH", body);
        Assert.Contains(">Valid<", body);
        Assert.Contains("Pro updates included until 31 Dec 2028", TextOf(body));
        Assert.Contains("Enterprise sign-in (Active Directory and SSO) Unlocked", TextOf(body));
        Assert.Contains("Coming later", body);
        Assert.DoesNotContain("Update period ended", body);
    }

    [Fact]
    public async Task ShowsUpdatesEnded()
    {
        string body = await StubbedPageAsync(
            Licensed(LicenseStatus.Valid, new DateOnly(2027, 12, 31), LicenseFeatures.EnterpriseSignIn)
        );

        Assert.Contains(
            "Update period ended on 31 Dec 2027. Pro plugins released until then keep working; newer ones need a renewed license.",
            TextOf(body)
        );
        Assert.Contains("mud-alert-text-info", body);
        Assert.Contains("Enterprise sign-in (Active Directory and SSO) Unlocked", TextOf(body));
    }

    [Fact]
    public async Task ShowsUnknownFeatureByName()
    {
        string body = await StubbedPageAsync(
            Licensed(LicenseStatus.Valid, new DateOnly(2028, 12, 31), LicenseFeatures.EnterpriseSignIn, "Foo")
        );

        Assert.Contains("Foo For a Pro plugin newer than this version Unlocked", TextOf(body));
    }

    [Fact]
    public async Task ShowsWrongInstallationReason()
    {
        string body = await StubbedPageAsync(
            Licensed(LicenseStatus.WrongInstallation, new DateOnly(2028, 12, 31), LicenseFeatures.EnterpriseSignIn)
        );

        Assert.Contains(">Wrong installation<", body);
        Assert.Contains("The license was made for another installation.", body);
        Assert.Contains("mud-alert-text-error", body);
        Assert.DoesNotContain("Unlocked", body);
        Assert.DoesNotContain("Pro updates included", body);
    }

    /// <summary>The text of the page: tags dropped, whitespace collapsed.</summary>
    private static string TextOf(string html) => Whitespace().Replace(Tag().Replace(html, " "), " ");

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex("\\s+")]
    private static partial Regex Whitespace();

    [Fact]
    public async Task Get_Home_WithoutLicense_HasNoBanner()
    {
        string body = await (await SignedInAsync(Role.Admin)).GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.DoesNotContain("license-banner", body);
    }

    [Fact]
    public async Task Get_Home_NavShowsLicenseOnlyToAdmins()
    {
        string admin = await (await SignedInAsync(Role.Admin)).GetStringAsync("/", TestContext.Current.CancellationToken);
        string viewer = await (await SignedInAsync(Role.Viewer)).GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("settings/license", admin);
        Assert.DoesNotContain("settings/license", viewer);
    }

    private static async Task<string> PluginPageAsync(Action<PluginFolders> fill, string? throwIn = null)
    {
        using PluginFolders plugins = new();
        fill(plugins);
        using AppFactory app = new();
        using WebApplicationFactory<Program> withPlugins = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", plugins.Root);
            b.UseSetting("TestPlugin:ThrowIn", throwIn);
        });
        HttpClient client = await SignedInAsync(withPlugins, Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/license", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return TextOf(WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task LicensePage_ListsRunningPlugins()
    {
        string text = await PluginPageAsync(p => p.AddTestPlugin());

        // The menu names the plugin too, so the row is checked as a whole: name, version, state.
        Assert.Contains($"Test plugin built for gateway {PluginVersion()} Running", text);
        Assert.DoesNotContain("No plugins installed.", text);
    }

    [Fact]
    public async Task LicensePage_ListsProblems()
    {
        string text = await PluginPageAsync(p => p.AddGarbage("Broken"));

        Assert.Contains("Broken Not a .NET assembly. Skipped", text);
    }

    [Fact]
    public async Task LicensePage_ListsFailedPlugins()
    {
        string text = await PluginPageAsync(p => p.AddTestPlugin(), throwIn: "Configure");

        Assert.Contains(
            $"{PluginFolders.TEST_PLUGIN} Failed to start: Test plugin throws in Configure. Failed",
            text
        );
    }

    [Fact]
    public async Task LicensePage_NoPlugins_SaysSo()
    {
        string text = await PluginPageAsync(_ => { });

        Assert.Contains("Plugins No plugins installed.", text);
    }

    private static string PluginVersion()
    {
        Version host = AndRod.Flangr.Web.Plugins.PluginCatalog.HostVersion;
        return $"{host.Major}.{host.Minor}";
    }
}
