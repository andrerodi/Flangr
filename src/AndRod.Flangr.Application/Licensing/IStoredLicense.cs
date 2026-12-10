using AndRod.Flangr.Domain.Licensing;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>The license file text this installation stores, as is, and the installation's id.</summary>
/// <param name="Text">The stored license file, or null if none was installed.</param>
public sealed record StoredLicense(string? Text, InstallationId InstallationId);

/// <summary>
/// The stored license in memory, readable without waiting. It follows the database: a newly stored license shows
/// up here without a restart.
/// </summary>
public interface IStoredLicense
{
    StoredLicense Current { get; }
}

/// <summary>An <see cref="IStoredLicense"/> that reads the database again on request.</summary>
public interface IStoredLicenseCache : IStoredLicense
{
    Task LoadAsync(CancellationToken ct);
}
