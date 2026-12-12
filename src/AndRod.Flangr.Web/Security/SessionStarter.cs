using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace AndRod.Flangr.Web.Security;

/// <summary>Starts a session as the sign-in page does after a password: a new id, a first activity, the claims.</summary>
public sealed class SessionStarter(SessionActivity activity, TimeProvider time) : ISessionStarter
{
    public ClaimsPrincipal Start(AuthenticatedUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        string sessionId = SessionClaims.NewSessionId();
        activity.Touch(sessionId); // the sign-in is the first activity of the session
        return SessionClaims.ToPrincipal(user, sessionId, time.GetUtcNow(), CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
