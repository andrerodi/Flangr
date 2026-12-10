using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.Application.Security;

/// <summary>A user who just proved who they are, as the sign-in hands it to the session.</summary>
/// <param name="SecurityStamp">Changes when the account's credentials or role change; null for accounts without one.</param>
public sealed record AuthenticatedUser(
    string Id,
    string UserName,
    string DisplayName,
    SignInMethod Method,
    Role Role,
    string? SecurityStamp
);
