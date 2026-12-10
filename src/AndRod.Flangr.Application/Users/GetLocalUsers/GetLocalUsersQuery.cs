using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Users.GetLocalUsers;

/// <summary>Lists the local accounts by user name. Never carries password hashes.</summary>
[RequiresRole(Role.Admin)]
public sealed record GetLocalUsersQuery : IQuery<Result<IReadOnlyList<LocalUserRow>>>;

public sealed record LocalUserRow(
    Guid Id,
    string UserName,
    string DisplayName,
    Role Role,
    bool IsEnabled,
    bool IsLockedOut
);

internal sealed class GetLocalUsersQueryHandler(IAppDbContext db)
    : IQueryHandler<GetLocalUsersQuery, Result<IReadOnlyList<LocalUserRow>>>
{
    public async ValueTask<Result<IReadOnlyList<LocalUserRow>>> Handle(
        GetLocalUsersQuery query,
        CancellationToken cancellationToken
    )
    {
        List<LocalUser> users = await db.Users.AsNoTracking().OrderBy(u => u.NormalizedUserName).ToListAsync(cancellationToken);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return Result.Success<IReadOnlyList<LocalUserRow>>(
            users
                .Select(u => new LocalUserRow(
                    u.Id,
                    u.UserName ?? string.Empty,
                    u.DisplayName,
                    u.Role,
                    u.IsEnabled,
                    u.LockoutEnd > now
                ))
                .ToList()
        );
    }
}
