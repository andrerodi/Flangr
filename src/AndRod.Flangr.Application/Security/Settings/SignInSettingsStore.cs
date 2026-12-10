using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Security.Settings;

internal static class SignInSettingsStore
{
    /// <summary>The tracked settings row; the default row is added when there is none yet.</summary>
    public static async Task<SignInSettings> LoadForUpdateAsync(this IAppDbContext db, CancellationToken cancellationToken)
    {
        SignInSettings? settings = await db.SignInSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = SignInSettings.CreateDefault();
            db.SignInSettings.Add(settings);
        }

        return settings;
    }

    /// <summary>Saves when the settings accepted the change; an invalid change is returned as it is.</summary>
    public static async Task<Result> SaveIfAsync(this IAppDbContext db, Result applied, CancellationToken cancellationToken) =>
        applied.IsSuccess ? await db.SaveAsync(cancellationToken) : applied;
}
