using AndRod.Flangr.Domain.Licensing;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>The license state of this installation. For display. Pro plugins verify the stored license text themselves
/// with <c>LicenseFile.Verify</c> and their own compiled-in public key; the core never decides whether a Pro feature
/// is on.</summary>
/// <param name="UpdatesUntil">The last day of included updates, whenever the signature is good.</param>
/// <param name="Features">The features in the license file, whenever its signature is good; they unlock only when
/// <see cref="Status"/> is <see cref="LicenseStatus.Valid"/>. Compared ignoring case.</param>
/// <param name="Reason">Why the license does not apply; <c>null</c> when it does or there is none.</param>
public sealed record LicenseInfo(
    LicenseStatus Status,
    string? Customer,
    DateOnly? UpdatesUntil,
    IReadOnlySet<string> Features,
    InstallationId InstallationId,
    string? Reason
)
{
    public IReadOnlySet<string> Features { get; init => field = LicenseFeatures.ToSet(value); } =
        LicenseFeatures.ToSet(Features);

    /// <summary>The state of an installation without a stored license.</summary>
    public static LicenseInfo None(InstallationId installation) =>
        new(LicenseStatus.None, null, null, LicenseFeatures.ToSet(null), installation, null);

    /// <summary>The state that follows from checking the stored license.</summary>
    public static LicenseInfo From(LicenseVerification verification, InstallationId installation)
    {
        ArgumentNullException.ThrowIfNull(verification);

        return new LicenseInfo(
            verification.Status,
            verification.Customer,
            verification.UpdatesUntil,
            verification.Features,
            installation,
            verification.Reason
        );
    }
}

/// <summary>The current license state, cached; read it rather than the database.</summary>
public interface ILicense
{
    Task<LicenseInfo> GetAsync(CancellationToken ct);

    /// <summary>Drops the cached state, e.g. after a new license was stored.</summary>
    void Invalidate();
}
