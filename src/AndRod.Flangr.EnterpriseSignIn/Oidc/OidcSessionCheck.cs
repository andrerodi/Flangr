using AndRod.Flangr.Application.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using System.Security.Claims;

namespace AndRod.Flangr.EnterpriseSignIn.Oidc;

/// <summary>
/// Switching OpenID Connect off also ends the sessions signed in with it. OIDC users are not looked up; their role is read again at their next sign-in.
/// </summary>
public sealed class OidcSessionCheck(EnterpriseSettingsCache settings) : ISessionCheck
{
    public SignInMethod Method => EnterpriseSignInMethods.OpenIdConnect;

    public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
        ValueTask.FromResult(settings.CurrentOrOff.Oidc.Enabled);
}
