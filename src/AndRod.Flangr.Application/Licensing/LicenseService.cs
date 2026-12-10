using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Licensing;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>
/// The license state in memory. A singleton: it reads through a scope of its own and never holds a DbContext.
/// The state is kept until <see cref="Invalidate"/>.
/// </summary>
public sealed class LicenseService(IServiceScopeFactory scopes, ILicenseVerifier verifier) : ILicense
{
    // One load at a time, so concurrent first calls read the database once.
    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile LicenseInfo? _cached;
    private int _generation;

    public async Task<LicenseInfo> GetAsync(CancellationToken ct)
    {
        if (_cached is { } info)
        {
            return info;
        }

        await _loading.WaitAsync(ct);
        try
        {
            if (_cached is { } loadedMeanwhile)
            {
                return loadedMeanwhile;
            }

            int generation = Volatile.Read(ref _generation);
            LicenseInfo loaded = await LoadAsync(ct);

            // An Invalidate during the load may have stored a newer license; then this result is not cached.
            if (generation == Volatile.Read(ref _generation))
            {
                _cached = loaded;
            }

            return loaded;
        }
        finally
        {
            _loading.Release();
        }
    }

    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _cached = null;
    }

    /// <remarks>
    /// Only reads, never writes: it runs inside commands, whose transaction holds SQLite's write lock, so a write from
    /// this scope's connection would wait for it and fail. <see cref="InstallationHousekeeping"/> creates the
    /// installation before the app serves requests.
    /// </remarks>
    private async Task<LicenseInfo> LoadAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        Installation installation =
            await db.Installations.AsNoTracking().ThisInstallationAsync(ct)
            ?? throw new InvalidOperationException(
                "The installation does not exist yet; InstallationHousekeeping creates it when the app starts."
            );

        if (installation.LicenseText is null)
        {
            return LicenseInfo.None(installation.Id);
        }

        LicenseVerification verification = verifier.Verify(installation.LicenseText, installation.Id);

        return LicenseInfo.From(verification, installation.Id);
    }
}

/// <summary>
/// Drops the cached license state and reloads the stored license text once a newly stored license is committed.
/// </summary>
internal sealed class InvalidateLicenseOnStored(ILicense license, IStoredLicenseCache stored)
    : INotificationHandler<LicenseStored>
{
    public async ValueTask Handle(LicenseStored notification, CancellationToken cancellationToken)
    {
        license.Invalidate();
        await stored.LoadAsync(cancellationToken);
    }
}
