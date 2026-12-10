using System.Security.Claims;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// Says whether a session signed in with <see cref="Method"/> may go on, after the sign-out and the session limits
/// were checked. A session of a method other than <see cref="SignInMethod.Local"/> needs at least one registered
/// check for its method, and every one of them must agree.
/// </summary>
public interface ISessionCheck
{
    SignInMethod Method { get; }

    ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct);
}
