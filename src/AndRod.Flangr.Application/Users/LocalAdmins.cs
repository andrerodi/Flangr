using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Users;

/// <summary>The rule that keeps the application manageable: an enabled administrator always remains.</summary>
public static class LocalAdmins
{
    public const string LastAdminMessage = "At least one enabled administrator must remain.";

    /// <summary>Whether <paramref name="userId"/> is an enabled administrator and no other enabled administrator exists.</summary>
    public static async Task<bool> IsLastEnabledAdminAsync(
        IAppDbContext db,
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        await db.Users.AnyAsync(u => u.Id == userId && u.Role == Role.Admin && u.IsEnabled, cancellationToken)
        && !await db.Users.AnyAsync(u => u.Id != userId && u.Role == Role.Admin && u.IsEnabled, cancellationToken);
}
