using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Settings;

public sealed class EnterpriseSettingsCacheTests : IAsyncDisposable
{
    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public void Current_BeforeLoad_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => _host.Cache.Current);
    }

    [Fact]
    public async Task CurrentOrOff_IsEverythingOffUntilLoaded_ThenTheLoadedSettings()
    {
        Assert.False(_host.Cache.IsLoaded);
        Assert.Same(EnterpriseSettingsCache.Off, _host.Cache.CurrentOrOff);
        Assert.False(_host.Cache.CurrentOrOff.ActiveDirectory.Enabled);
        Assert.False(_host.Cache.CurrentOrOff.Oidc.Enabled);

        await _host.Cache.LoadAsync(Ct);

        Assert.True(_host.Cache.IsLoaded);
        Assert.Same(_host.Cache.Current, _host.Cache.CurrentOrOff);
    }

    [Fact]
    public async Task LoadAsync_EmptyDatabase_CreatesDefaults()
    {
        await _host.Cache.LoadAsync(Ct);
        await _host.Cache.LoadAsync(Ct);

        Assert.False(_host.Cache.Current.ActiveDirectory.Enabled);
        Assert.False(_host.Cache.Current.Oidc.Enabled);
        await using EnterpriseSignInDbContext db = _host.CreateContext();
        Assert.Equal(1, await db.Settings.CountAsync(Ct));
    }

    [Fact]
    public async Task SavingSettings_ReloadsTheCache_AndRaisesChanged()
    {
        await _host.Cache.LoadAsync(Ct);
        int changed = 0;
        _host.Cache.Changed += () => changed++;

        await _host.WithServiceAsync(s =>
            s.UpdateOidcAsync(
                new OidcSettingsInput(
                    true,
                    "Corp",
                    "https://idp.example.com",
                    "client",
                    "secret",
                    "email",
                    "groups",
                    [new GroupRoleMapping("Admins", Role.Admin)]
                ),
                Ct
            )
        );

        Assert.True(_host.Cache.Current.Oidc.Enabled);
        Assert.Equal("Corp", _host.Cache.Current.Oidc.DisplayName);
        Assert.Equal(1, changed);
    }
}
