using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace AndRod.Flangr.Web.Security;

/// <summary>Checks the user of an open circuit every minute, so a revoked or expired session ends without a request.</summary>
public sealed class SessionRevalidationProvider(ILoggerFactory loggerFactory, SessionValidator validator)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override Task<bool> ValidateAuthenticationStateAsync(
        AuthenticationState authenticationState,
        CancellationToken cancellationToken
    ) => validator.IsValidAsync(authenticationState.User, cancellationToken);
}
