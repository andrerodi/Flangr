using System.Globalization;
using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Web.Security;

/// <summary>
/// Decides whether a signed-in session may go on: not signed out and within the session limits for everyone; for
/// local users also that the account still exists, is enabled and has the stamp and role the session was issued with;
/// for every other method what the <see cref="ISessionCheck"/>s registered for it say (all must agree, and a method
/// without any check is refused).
/// </summary>
public sealed class SessionValidator(
    SessionActivity activity,
    SignInSettingsCache settings,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<SessionValidator> logger
)
{
    public async Task<bool> IsValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        try
        {
            return await CheckAsync(principal, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never let a broken session through, and never log its claims.
            logger.LogError(ex, "A session could not be checked and is ended.");
            return false;
        }
    }

    private async Task<bool> CheckAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        string? sessionId = principal.FindFirstValue(SessionClaims.SESSION_ID);
        if (
            principal.Identity is not { IsAuthenticated: true }
            || string.IsNullOrEmpty(sessionId)
            || !long.TryParse(
                principal.FindFirstValue(SessionClaims.SIGNED_IN_AT),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long signedInSeconds
            )
            || SessionClaims.ToCurrentUser(principal) is not { } user
        )
        {
            return false;
        }

        // Signed out, in this browser or another. Checked before the activity, which would start a fresh idle clock.
        if (activity.IsRevoked(sessionId))
        {
            return false;
        }

        SessionVerdict verdict = settings.Current.SessionLimits.Evaluate(
            DateTimeOffset.FromUnixTimeSeconds(signedInSeconds),
            activity.LastActivity(sessionId),
            time.GetUtcNow()
        );
        if (verdict != SessionVerdict.Valid)
        {
            return false;
        }

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        if (user.Method != SignInMethod.Local)
        {
            return await OtherMethodAsync(scope.ServiceProvider, user, principal, cancellationToken);
        }

        if (!Guid.TryParse(user.Id, out Guid id))
        {
            return false;
        }

        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
        LocalUser? local = await users.FindByIdAsync(id.ToString());
        cancellationToken.ThrowIfCancellationRequested();

        return local is { IsEnabled: true }
            && local.Role == user.Role
            && local.SecurityStamp is { } stamp
            && stamp == principal.FindFirstValue(SessionClaims.SECURITY_STAMP);
    }

    // A check that throws ends only the sessions of its own method.
    private async Task<bool> OtherMethodAsync(
        IServiceProvider services,
        CurrentUser user,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken
    )
    {
        bool anyCheck = false;
        foreach (ISessionCheck check in services.GetServices<ISessionCheck>())
        {
            if (check.Method != user.Method)
            {
                continue;
            }

            anyCheck = true;
            try
            {
                if (!await check.IsStillValidAsync(user, principal, cancellationToken))
                {
                    return false;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The session check {Check} failed; the session is ended.", check.GetType().FullName);
                return false;
            }
        }

        return anyCheck;
    }
}
