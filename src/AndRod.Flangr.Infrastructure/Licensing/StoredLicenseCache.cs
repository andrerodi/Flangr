using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Licensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Licensing;

/// <summary>
/// The stored license text and installation id, kept in memory for code that cannot wait for the database, such as
/// the sign-in button's predicate. A singleton that reads through a scope of its own. Loaded at start and after
/// every <see cref="LicenseStored"/>.
/// </summary>
public sealed class StoredLicenseCache(IServiceScopeFactory scopes) : IStoredLicenseCache
{
    private volatile StoredLicense? _current;

    /// <exception cref="InvalidOperationException">Not loaded yet.</exception>
    public StoredLicense Current =>
        _current ?? throw new InvalidOperationException("The stored license is not loaded yet; call LoadAsync at start.");

    public async Task LoadAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        // The first start: this runs before InstallationHousekeeping, so it may be the one that creates the row.
        Installation installation = await db.EnsureThisInstallationAsync(ct);

        _current = new StoredLicense(installation.LicenseText, installation.Id);
    }
}
