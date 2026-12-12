using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public sealed class ActiveDirectorySessionCheckTests : IAsyncDisposable
{
    private static readonly CurrentUser AdUser = new(
        "ad:jdoe",
        "jdoe",
        "John Doe",
        EnterpriseSignInMethods.ActiveDirectory,
        Role.Admin
    );

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private ActiveDirectorySessionCheck Check => _host.Get<ActiveDirectorySessionCheck>();

    private async Task SetDirectoryAsync(bool enabled)
    {
        Result saved = await _host.WithServiceAsync(s =>
            s.UpdateActiveDirectoryAsync(
                new ActiveDirectorySettingsInput(
                    enabled,
                    "dc.corp.local",
                    636,
                    DirectorySecurity.Ldaps,
                    "DC=corp,DC=local",
                    "svc",
                    "svc-pw",
                    [new GroupRoleMapping("Admins", Role.Admin)]
                ),
                Ct
            )
        );
        Assert.True(saved.IsSuccess);
    }

    private Task<bool> IsStillValidAsync() => Check.IsStillValidAsync(AdUser, new ClaimsPrincipal(), Ct).AsTask();

    [Fact]
    public void Method_IsActiveDirectory()
    {
        Assert.Equal(SignInMethod.From("ActiveDirectory"), Check.Method);
    }

    [Fact]
    public async Task SessionCheck_AdOn_IsValid()
    {
        await SetDirectoryAsync(true);

        Assert.True(await IsStillValidAsync());
    }

    [Fact]
    public async Task SessionCheck_AdSwitchedOff_EndsSession()
    {
        await SetDirectoryAsync(true);
        Assert.True(await IsStillValidAsync());

        await SetDirectoryAsync(false);

        Assert.False(await IsStillValidAsync());
    }

    // The plugin failed to start, so its settings never loaded: directory sessions end, nothing throws.
    [Fact]
    public async Task SessionCheck_SettingsNotLoaded_EndsSession()
    {
        Assert.False(await IsStillValidAsync());
    }
}
