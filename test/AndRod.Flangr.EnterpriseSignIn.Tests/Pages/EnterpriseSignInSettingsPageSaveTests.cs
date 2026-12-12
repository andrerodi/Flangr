using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Components;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using AngleSharp.Dom;
using Ardalis.Result;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Pages;

/// <summary>
/// The settings page saving its forms: rendered with bUnit on the plugin's services over an in-memory database, as
/// saving needs the page's interactivity, which a plain request does not have.
/// </summary>
public sealed class EnterpriseSignInSettingsPageSaveTests : BunitContext, IAsyncLifetime
{
    // Generous: the whole suite runs in parallel, and the page loads from a database first.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly EnterpriseTestHost _host = new();

    public EnterpriseSignInSettingsPageSaveTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddScoped(_ => new EnterpriseSettingsService(
            _host.CreateContext(),
            _host.Cache,
            _host.Directory
        ));
    }

    public async ValueTask InitializeAsync() => await _host.Cache.LoadAsync(Xunit.TestContext.Current.CancellationToken);

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        await base.DisposeAsync();
        await _host.DisposeAsync();
    }

    private IRenderedComponent<EnterpriseSignInSettingsPage> RenderPage()
    {
        // MudBlazor's selects need their popover host, as in the app.
        Render<MudPopoverProvider>();
        IRenderedComponent<EnterpriseSignInSettingsPage> page = Render<EnterpriseSignInSettingsPage>();
        page.WaitForElement(".pop-panel", Wait);
        return page;
    }

    private static IElement Field(IRenderedComponent<EnterpriseSignInSettingsPage> page, string label) =>
        page.FindComponents<MudTextField<string>>().Single(f => f.Instance.Label == label).Find("input");

    private static async Task TypeAsync(IRenderedComponent<EnterpriseSignInSettingsPage> page, string label, string text) =>
        await Field(page, label).InputAsync(new ChangeEventArgs { Value = text });

    // The panels in page order: Active Directory, then OpenID Connect.
    private static IElement Panel(IRenderedComponent<EnterpriseSignInSettingsPage> page, int index) =>
        page.FindAll(".pop-panel")[index];

    private static IElement Button(IElement panel, string text) =>
        panel.QuerySelectorAll("button").First(b => b.TextContent.Trim() == text);

    private async Task<EnterpriseSignInSettings> StoredAsync()
    {
        await using EnterpriseSignInDbContext db = _host.CreateContext();
        return await db.Settings.AsNoTracking().SingleAsync(Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Page_SavesActiveDirectorySettings()
    {
        IRenderedComponent<EnterpriseSignInSettingsPage> page = RenderPage();

        await page.FindComponents<MudSwitch<bool>>()[0].Find("input").ChangeAsync(new ChangeEventArgs { Value = true });
        await TypeAsync(page, "Server", "dc01.customer.local");
        await TypeAsync(page, "Search base", "DC=customer,DC=local");
        await TypeAsync(page, "Service account", "svc-flangr");
        await TypeAsync(page, "Service account password", "s3rvice-pass");
        await Button(Panel(page, 0), "Add mapping").ClickAsync(new());
        await TypeAsync(page, "Group name", "OT-Admins");
        await Button(Panel(page, 0), "Save").ClickAsync(new());

        EnterpriseSignInSettings stored = await StoredAsync();
        ActiveDirectorySettings ad = stored.ActiveDirectory;
        Assert.True(ad.Enabled);
        Assert.Equal("dc01.customer.local", ad.Host);
        Assert.Equal(636, ad.Port);
        Assert.Equal("DC=customer,DC=local", ad.SearchBase);
        Assert.Equal("svc-flangr", ad.ServiceAccount);
        Assert.False(ad.ServiceAccountPassword.IsEmpty);
        Assert.Equal([new GroupRoleMapping("OT-Admins", Role.Viewer)], ad.Mappings);
        Assert.True(_host.Cache.Current.ActiveDirectory.Enabled);
        // The password is never shown again: the field is empty, with a hint that one is stored.
        page.WaitForAssertion(
            () => Assert.Equal("", Field(page, "Service account password").GetAttribute("value") ?? ""),
            Wait
        );
        Assert.Contains("unchanged", page.Markup);
        Assert.DoesNotContain("s3rvice-pass", page.Markup);
    }

    [Fact]
    public async Task Page_SaveRefused_ShowsWhy()
    {
        IRenderedComponent<EnterpriseSignInSettingsPage> page = RenderPage();

        await page.FindComponents<MudSwitch<bool>>()[0].Find("input").ChangeAsync(new ChangeEventArgs { Value = true });
        await TypeAsync(page, "Server", "dc01.customer.local");
        await TypeAsync(page, "Search base", "DC=customer,DC=local");
        await TypeAsync(page, "Service account", "svc-flangr");
        await Button(Panel(page, 0), "Save").ClickAsync(new());

        page.WaitForAssertion(() => Assert.Contains("Enter the service account password.", page.Markup), Wait);
        Assert.False((await StoredAsync()).ActiveDirectory.Enabled);
    }

    [Fact]
    public async Task TestDialog_WrongPassword_ShowsWhyAndClearsThePassword()
    {
        _host
            .Directory.AuthenticateAsync(
                Arg.Any<ActiveDirectorySettings>(),
                Arg.Any<DirectoryUserName>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<DirectoryUser>.Unauthorized());
        IRenderedComponent<MudDialogProvider> dialogs = Render<MudDialogProvider>();
        IRenderedComponent<EnterpriseSignInSettingsPage> page = RenderPage();
        await TypeAsync(page, "Server", "dc01.customer.local");
        await TypeAsync(page, "Search base", "DC=customer,DC=local");
        await TypeAsync(page, "Service account", "svc-flangr");
        await TypeAsync(page, "Service account password", "s3rvice-pass");
        await Button(Panel(page, 0), "Add mapping").ClickAsync(new());
        await TypeAsync(page, "Group name", "OT-Admins");

        _ = Button(Panel(page, 0), "Test with a user…").ClickAsync(new());
        dialogs.WaitForElement(".pop-dialog input", Wait);
        IReadOnlyList<IRenderedComponent<MudTextField<string>>> fields = dialogs.FindComponents<MudTextField<string>>();
        await fields.Single(f => f.Instance.Label == "User name").Find("input").InputAsync(new ChangeEventArgs { Value = "jdoe" });
        await fields.Single(f => f.Instance.Label == "Password").Find("input").InputAsync(new ChangeEventArgs { Value = "wrong-pass" });
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Run test").ClickAsync(new());

        dialogs.WaitForAssertion(() => Assert.Contains("The user name or password is wrong.", dialogs.Markup), Wait);
        Assert.DoesNotContain("wrong-pass", dialogs.Markup);
        // A test saves nothing.
        Assert.False((await StoredAsync()).ActiveDirectory.Enabled);
        Assert.Equal("", (await StoredAsync()).ActiveDirectory.Host);
    }

    [Fact]
    public async Task Page_SavesOidcSettings()
    {
        IRenderedComponent<EnterpriseSignInSettingsPage> page = RenderPage();

        await TypeAsync(page, "Button text", "Contoso ID");
        await TypeAsync(page, "Authority", "https://login.contoso.test/v2.0");
        await TypeAsync(page, "Client id", "client-1");
        await TypeAsync(page, "Client secret", "client-secret-1");
        await Button(Panel(page, 1), "Save").ClickAsync(new());

        OidcSettings oidc = (await StoredAsync()).Oidc;
        Assert.Equal("Contoso ID", oidc.DisplayName);
        Assert.Equal("https://login.contoso.test/v2.0", oidc.Authority);
        Assert.Equal("client-1", oidc.ClientId);
        Assert.False(oidc.ClientSecret.IsEmpty);
        page.WaitForAssertion(() => Assert.DoesNotContain("client-secret-1", page.Markup), Wait);
    }
}
