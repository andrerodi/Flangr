using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Licensing;

public static class InstallationQueries
{
    /// <summary>
    /// This installation, or <c>null</c> before <see cref="EnsureThisInstallationAsync"/> created it. Only that method
    /// creates it (at start, never in a request), so there is one; ordered anyway, so every reader gets the same row.
    /// </summary>
    public static Task<Installation?> ThisInstallationAsync(
        this IQueryable<Installation> installations,
        CancellationToken ct
    ) => installations.OrderBy(i => i.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// The one place that creates the installation: returns it, creating and saving it first if there is none. Called
    /// at start only (by <see cref="InstallationHousekeeping"/> and the stored license cache, whichever runs first),
    /// never from a request, so it never waits for a command's write lock.
    /// </summary>
    public static async Task<Installation> EnsureThisInstallationAsync(this IAppDbContext db, CancellationToken ct)
    {
        Installation? installation = await db.Installations.ThisInstallationAsync(ct);
        if (installation is null)
        {
            installation = Installation.Create();
            db.Installations.Add(installation);
            await db.SaveChangesAsync(ct);
        }

        return installation;
    }
}
