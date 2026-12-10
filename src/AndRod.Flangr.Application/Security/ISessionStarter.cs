using System.Security.Claims;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// Starts a session for a user who just proved who they are by a means outside the core, such as a sign-in
/// plugin's identity provider. The principal is what the sign-in hands to the cookie handler.
/// </summary>
public interface ISessionStarter
{
    /// <summary>A principal with a new session id; the session counts as active right away.</summary>
    ClaimsPrincipal Start(AuthenticatedUser user);
}
