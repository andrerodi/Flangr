using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Oidc;

public sealed class OidcSessionCheckTests : IAsyncDisposable
{
    private static readonly CurrentUser OidcUser = new(
        "oidc:abc-123",
        "jane@contoso",
        "Jane Doe",
        EnterpriseSignInMethods.OpenIdConnect,
        Role.Engineer
    );

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private OidcSessionCheck Check => _host.Get<OidcSessionCheck>();

    private async Task SetOidcAsync(bool enabled)
    {
        Result saved = await _host.WithServiceAsync(s =>
            s.UpdateOidcAsync(
                new OidcSettingsInput(
                    enabled,
                    "Contoso ID",
                    "https://idp.test",
                    "client-1",
                    "client-secret-1",
                    "",
                    "groups",
                    [new GroupRoleMapping("ops", Role.Engineer)]
                ),
                Ct
            )
        );
        Assert.True(saved.IsSuccess);
    }

    private Task<bool> IsStillValidAsync() => Check.IsStillValidAsync(OidcUser, new ClaimsPrincipal(), Ct).AsTask();

    [Fact]
    public void Method_IsOpenIdConnect()
    {
        Assert.Equal(SignInMethod.From("OpenIdConnect"), Check.Method);
    }

    [Fact]
    public async Task SessionCheck_OidcOn_IsValid()
    {
        await SetOidcAsync(true);

        Assert.True(await IsStillValidAsync());
    }

    [Fact]
    public async Task SessionCheck_OidcSwitchedOff_EndsSession()
    {
        await SetOidcAsync(true);
        Assert.True(await IsStillValidAsync());

        await SetOidcAsync(false);

        Assert.False(await IsStillValidAsync());
    }

    // The plugin failed to start, so its settings never loaded: OIDC sessions end, nothing throws.
    [Fact]
    public async Task SessionCheck_SettingsNotLoaded_EndsSession()
    {
        Assert.False(await IsStillValidAsync());
    }
}
