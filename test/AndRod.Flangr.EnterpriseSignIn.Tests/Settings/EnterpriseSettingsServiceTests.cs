using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Settings;

public sealed class EnterpriseSettingsServiceTests : IAsyncDisposable
{
    private static readonly GroupRoleMapping[] AdminMapping = [new("Admins", Role.Admin)];

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static ActiveDirectorySettingsInput AdForm(
        string? password = "svc-pw",
        bool enabled = true,
        string host = "dc.corp.local"
    ) => new(enabled, host, 636, DirectorySecurity.Ldaps, "DC=corp,DC=local", "svc", password, AdminMapping);

    private static OidcSettingsInput OidcForm(
        string? secret = "client-secret",
        bool enabled = true,
        string authority = "https://idp.example.com"
    ) => new(enabled, "Corp", authority, "client", secret, "email", "groups", AdminMapping);

    private Task<Result> SendAsync(ActiveDirectorySettingsInput form) =>
        _host.WithServiceAsync(s => s.UpdateActiveDirectoryAsync(form, Ct));

    private Task<Result> SendAsync(OidcSettingsInput form) => _host.WithServiceAsync(s => s.UpdateOidcAsync(form, Ct));

    private async Task<EnterpriseSignInSettings> StoredAsync()
    {
        await using EnterpriseSignInDbContext db = _host.CreateContext();
        return await db.Settings.AsNoTracking().SingleAsync(Ct);
    }

    [Fact]
    public async Task UpdateActiveDirectory_WithoutNewPassword_KeepsTheStoredPassword()
    {
        Assert.True((await SendAsync(AdForm("first-pw"))).IsSuccess);

        Result result = await SendAsync(AdForm(password: null) with { ServiceAccount = "svc2" });

        Assert.True(result.IsSuccess);
        EnterpriseSignInSettings stored = await StoredAsync();
        Assert.Equal("svc2", stored.ActiveDirectory.ServiceAccount);
        Assert.Equal("first-pw", stored.ActiveDirectory.ServiceAccountPassword.Value);

        Assert.True((await SendAsync(AdForm(password: "  "))).IsSuccess);
        Assert.Equal("first-pw", (await StoredAsync()).ActiveDirectory.ServiceAccountPassword.Value);

        Assert.True((await SendAsync(AdForm("changed"))).IsSuccess);
        Assert.Equal("changed", (await StoredAsync()).ActiveDirectory.ServiceAccountPassword.Value);
    }

    [Fact]
    public async Task UpdateOidc_WithoutNewSecret_KeepsTheStoredSecret()
    {
        Assert.True((await SendAsync(OidcForm("first-secret"))).IsSuccess);

        Result result = await SendAsync(OidcForm(secret: null));

        Assert.True(result.IsSuccess);
        Assert.Equal("first-secret", (await StoredAsync()).Oidc.ClientSecret.Value);
        Assert.Equal("first-secret", _host.Cache.Current.Oidc.ClientSecret.Value);

        Assert.True((await SendAsync(OidcForm(secret: "   "))).IsSuccess);
        Assert.Equal("first-secret", (await StoredAsync()).Oidc.ClientSecret.Value);
    }

    [Fact]
    public async Task UpdateOidc_AuthorityChanged_BlankSecret_IsInvalid_UnlessNothingIsStored()
    {
        Assert.Equal(ResultStatus.Ok, (await SendAsync(OidcForm(secret: null))).Status);
        Assert.True((await SendAsync(OidcForm("first-secret"))).IsSuccess);

        Result moved = await SendAsync(OidcForm(secret: null, authority: "https://evil.example.com"));
        Result sameAuthority = await SendAsync(OidcForm(secret: null, authority: " HTTPS://IDP.example.com "));

        Assert.Equal(ResultStatus.Invalid, moved.Status);
        Assert.Contains(
            "Enter the client secret again because the authority changed.",
            moved.ValidationErrors.Select(e => e.ErrorMessage)
        );
        Assert.True(sameAuthority.IsSuccess);
        Assert.Equal("first-secret", (await StoredAsync()).Oidc.ClientSecret.Value);
        Assert.True((await SendAsync(OidcForm(secret: "new-secret", authority: "https://other.example.com"))).IsSuccess);
    }

    [Fact]
    public async Task UpdateActiveDirectory_EnabledWithoutAnyPassword_IsInvalid()
    {
        foreach (string? blank in new[] { null, "", "   " })
        {
            Result result = await SendAsync(AdForm(password: blank));

            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains("Enter the service account password.", result.ValidationErrors.Select(e => e.ErrorMessage));
        }

        Assert.True((await SendAsync(AdForm(password: null, enabled: false))).IsSuccess);
        Assert.False((await StoredAsync()).ActiveDirectory.Enabled);
        Assert.True((await SendAsync(AdForm("first-pw"))).IsSuccess);
        Assert.True((await SendAsync(AdForm(password: null))).IsSuccess);
    }

    [Fact]
    public async Task UpdateActiveDirectory_ServerChanged_BlankPassword_IsInvalid()
    {
        Assert.True((await SendAsync(AdForm("first-pw"))).IsSuccess);

        foreach (
            ActiveDirectorySettingsInput form in new[]
            {
                AdForm(password: null, host: "evil.example.com"),
                AdForm(password: null) with { Port = 389 },
                AdForm(password: null) with { Security = DirectorySecurity.StartTls },
            }
        )
        {
            Result result = await SendAsync(form);

            Assert.Equal(ResultStatus.Invalid, result.Status);
            Assert.Contains(
                "Enter the service account password again because the server changed.",
                result.ValidationErrors.Select(e => e.ErrorMessage)
            );
        }

        EnterpriseSignInSettings stored = await StoredAsync();
        Assert.Equal("dc.corp.local", stored.ActiveDirectory.Host);
        Assert.Equal("first-pw", stored.ActiveDirectory.ServiceAccountPassword.Value);
        Assert.True((await SendAsync(AdForm("pw2", host: "other.corp.local"))).IsSuccess);
    }

    [Fact]
    public void Inputs_NeverPrintSecrets()
    {
        string ad = AdForm("s3cret-ad").ToString();
        string oidc = OidcForm("s3cret-oidc").ToString();

        Assert.DoesNotContain("s3cret", ad + oidc);
        Assert.Contains("dc.corp.local", ad);
        Assert.Contains("https://idp.example.com", oidc);
    }

    [Fact]
    public async Task UpdateOidc_AuthorityMustBeHttps_EvenWhileDisabled()
    {
        Result http = await SendAsync(OidcForm(enabled: false, authority: "http://idp.example.com"));
        Result junk = await SendAsync(OidcForm(enabled: false, authority: "not a url"));
        Result blank = await SendAsync(OidcForm(enabled: false, authority: ""));

        Assert.Equal(ResultStatus.Invalid, http.Status);
        Assert.Equal(ResultStatus.Invalid, junk.Status);
        Assert.True(blank.IsSuccess);
    }

    [Fact]
    public async Task UpdateActiveDirectory_Invalid_ReturnsInvalid_AndCacheUnchanged()
    {
        await _host.Cache.LoadAsync(Ct);

        Assert.True((await SendAsync(AdForm("pw"))).IsSuccess);

        // Port and search base would be accepted on their own; the blank host must stop the whole save.
        Result result = await SendAsync(AdForm(host: "") with { Port = 389, SearchBase = "DC=changed" });

        Assert.Equal(ResultStatus.Invalid, result.Status);
        foreach (ActiveDirectorySettings ad in new[] { _host.Cache.Current.ActiveDirectory, (await StoredAsync()).ActiveDirectory })
        {
            Assert.Equal("dc.corp.local", ad.Host);
            Assert.Equal(636, ad.Port);
            Assert.Equal("DC=corp,DC=local", ad.SearchBase);
        }
    }

    [Fact]
    public async Task Update_MissingFields_IsInvalid()
    {
        Result ad = await SendAsync(AdForm() with { Host = null!, Mappings = null! });
        Result oidc = await SendAsync(OidcForm() with { ClientId = null!, Mappings = null! });

        Assert.Equal(ResultStatus.Invalid, ad.Status);
        Assert.Contains("Group mappings are required.", ad.ValidationErrors.Select(e => e.ErrorMessage));
        Assert.Equal(ResultStatus.Invalid, oidc.Status);
        Assert.Contains("Group mappings are required.", oidc.ValidationErrors.Select(e => e.ErrorMessage));
    }

    [Fact]
    public async Task Get_ReturnsTheStoredSettings_OrTheDefaults()
    {
        EnterpriseSnapshot empty = await _host.WithServiceAsync(s => s.GetAsync(Ct));
        Assert.False(empty.ActiveDirectory.Enabled);
        Assert.Equal("groups", empty.Oidc.RoleClaim);

        await SendAsync(AdForm("pw"));
        EnterpriseSnapshot saved = await _host.WithServiceAsync(s => s.GetAsync(Ct));

        Assert.Equal("dc.corp.local", saved.ActiveDirectory.Host);
        Assert.Equal("pw", saved.ActiveDirectory.ServiceAccountPassword.Value);
    }

}
