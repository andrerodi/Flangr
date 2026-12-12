using System.Buffers.Text;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Security;

/// <summary>The claims a signed-in session carries, and the mapping to and from <see cref="CurrentUser"/>.</summary>
public static class SessionClaims
{
    public const string METHOD = "flangr:method";
    public const string SIGNED_IN_AT = "flangr:signed_in_at";
    public const string SESSION_ID = "flangr:sid";
    public const string DISPLAY_NAME = "flangr:display_name";

    /// <summary>Identity's own claim type for the security stamp.</summary>
    public static readonly string SECURITY_STAMP = new ClaimsIdentityOptions().SecurityStampClaimType;

    public static ClaimsPrincipal ToPrincipal(
        AuthenticatedUser user,
        string sessionId,
        DateTimeOffset signedInAt,
        string scheme
    )
    {
        ArgumentNullException.ThrowIfNull(user);

        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.UserName),
            new(DISPLAY_NAME, user.DisplayName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(METHOD, user.Method.Value),
            new(SESSION_ID, sessionId),
            new(SIGNED_IN_AT, signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ];
        if (user.SecurityStamp is not null)
        {
            claims.Add(new Claim(SECURITY_STAMP, user.SecurityStamp));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, scheme, ClaimTypes.Name, ClaimTypes.Role));
    }

    /// <summary>
    /// The user of a session, or null when not signed in or a claim is missing or unknown. Any valid method name is
    /// taken, a plugin's too; whether its session may go on is for the session checks to say.
    /// </summary>
    public static CurrentUser? ToCurrentUser(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        if (principal.Identity is not { IsAuthenticated: true })
        {
            return null;
        }

        string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        string? userName = principal.FindFirstValue(ClaimTypes.Name);
        string? displayName = principal.FindFirstValue(DISPLAY_NAME);

        if (
            id is null
            || userName is null
            || displayName is null
            || principal.FindFirstValue(METHOD) is not { } methodName
            || !SignInMethod.TryFrom(methodName, out SignInMethod method)
            || method == SignInMethod.System
            || !TryParseName(principal.FindFirstValue(ClaimTypes.Role), out Role role)
        )
        {
            return null;
        }

        return new CurrentUser(id, userName, displayName, method, role);
    }

    // By name only: Enum.TryParse also takes numbers, so "2" would become a role nobody granted by name.
    private static bool TryParseName<T>(string? value, out T result)
        where T : struct, Enum =>
        Enum.TryParse(value, out result) && Enum.IsDefined(result) && Enum.GetName(result) == value;

    /// <summary>128 random bits, base64url.</summary>
    public static string NewSessionId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
}
