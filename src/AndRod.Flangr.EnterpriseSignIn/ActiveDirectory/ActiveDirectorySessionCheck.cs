using AndRod.Flangr.Application.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using System.Security.Claims;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>
/// Switching Active Directory off also ends the sessions signed in with it. Directory users are not looked up; their role is read again at their next sign-in.
/// </summary>
public sealed class ActiveDirectorySessionCheck(EnterpriseSettingsCache settings) : ISessionCheck
{
    public SignInMethod Method => EnterpriseSignInMethods.ActiveDirectory;

    public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
        ValueTask.FromResult(settings.CurrentOrOff.ActiveDirectory.Enabled);
}
