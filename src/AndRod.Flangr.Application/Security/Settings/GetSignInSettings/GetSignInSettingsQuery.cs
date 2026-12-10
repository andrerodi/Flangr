using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Security.Settings.GetSignInSettings;

/// <summary>Reads the sign-in settings for the settings page. Never carries a secret.</summary>
[RequiresRole(Role.Admin)]
public sealed record GetSignInSettingsQuery : IQuery<Result<SignInSettingsView>>;

/// <param name="LocalUserCount">All local accounts, enabled or not.</param>
/// <param name="LocalAdminNames">The user names of the enabled local administrators.</param>
public sealed record SignInSettingsView(
    SessionLimits SessionLimits,
    int LocalUserCount,
    IReadOnlyList<string> LocalAdminNames
);

internal sealed class GetSignInSettingsQueryHandler(IAppDbContext db)
    : IQueryHandler<GetSignInSettingsQuery, Result<SignInSettingsView>>
{
    public async ValueTask<Result<SignInSettingsView>> Handle(
        GetSignInSettingsQuery query,
        CancellationToken cancellationToken
    )
    {
        SignInSettings settings =
            await db.SignInSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken)
            ?? SignInSettings.CreateDefault();

        int count = await db.Users.CountAsync(cancellationToken);
        List<string> admins = await db
            .Users.Where(u => u.Role == Role.Admin && u.IsEnabled)
            .OrderBy(u => u.NormalizedUserName)
            .Select(u => u.UserName ?? string.Empty)
            .ToListAsync(cancellationToken);

        return new SignInSettingsView(
            settings.SessionLimits,
            count,
            admins
        );
    }
}
