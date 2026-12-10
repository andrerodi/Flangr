namespace AndRod.Flangr.Domain.Licensing;

/// <summary>The outcome of checking a license file. Details are filled in whenever the signature is good.</summary>
/// <param name="UpdatesUntil">
/// The last day of included updates: feature versions built on or before it are unlocked, forever.
/// </param>
/// <param name="Features">The licensed feature names; empty when unknown. Compared ignoring case.</param>
public sealed record LicenseVerification(
    LicenseStatus Status,
    string? Customer,
    DateOnly? UpdatesUntil,
    IReadOnlySet<string> Features,
    string? Reason
)
{
    public IReadOnlySet<string> Features { get; init => field = LicenseFeatures.ToSet(value); } =
        LicenseFeatures.ToSet(Features);

    /// <summary>Whether a version of <paramref name="feature"/> built on <paramref name="builtOn"/> may run.</summary>
    public bool Unlocks(string feature, DateOnly builtOn) =>
        Status == LicenseStatus.Valid && UpdatesUntil >= builtOn && Features.Contains(feature);
}
