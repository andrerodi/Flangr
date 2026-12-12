using AndRod.Flangr.Application.Security;

namespace AndRod.Flangr.EnterpriseSignIn;

/// <summary>
/// The plugin's sign-in methods. Their values are the session claims the core used before these methods moved into
/// the plugin, so sessions signed in before an upgrade stay readable: never change them.
/// </summary>
public static class EnterpriseSignInMethods
{
    public static readonly SignInMethod ActiveDirectory = SignInMethod.From("ActiveDirectory");

    public static readonly SignInMethod OpenIdConnect = SignInMethod.From("OpenIdConnect");
}
