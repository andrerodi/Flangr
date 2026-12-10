using System.Globalization;
using AndRod.Flangr.Domain.Licensing;
using Standard.Licensing;
using Standard.Licensing.Validation;

namespace AndRod.Flangr.Licensing;

public sealed record LicenseRequest(
    string Customer,
    string? Email,
    Guid InstallationId,
    DateOnly UpdatesUntil,
    IReadOnlyCollection<string> Features
);

public static class LicenseFile
{
    /// <summary>
    /// Signs a license that unlocks <see cref="LicenseRequest.Features"/> in versions built through
    /// <see cref="LicenseRequest.UpdatesUntil"/> (UTC). It is stored as the expiration, at the start of the day after.
    /// </summary>
    /// <exception cref="ArgumentException">The request names no feature.</exception>
    public static string Sign(LicenseRequest request, string encryptedPrivateKey, string passphrase)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Features is null || request.Features.Count == 0)
        {
            throw new ArgumentException("A license must unlock at least one feature.", nameof(request));
        }

        DateTime expiration = request.UpdatesUntil.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var attributes = new Dictionary<string, string>
        {
            [LicenseFields.InstallationId] = request.InstallationId.ToString("D"),
        };

        return License
            .New()
            .WithUniqueIdentifier(Guid.NewGuid())
            .As(LicenseType.Standard)
            .ExpiresAt(expiration)
            .WithMaximumUtilization(1)
            .LicensedTo(c =>
            {
                c.Name = request.Customer;
                c.Email = request.Email;
            })
            .WithProductFeatures(
                LicenseFeatures.ToSet(request.Features).ToDictionary(name => name, _ => LicenseFields.Enabled)
            )
            .WithAdditionalAttributes(attributes)
            .CreateAndSignWithPrivateKey(encryptedPrivateKey, passphrase)
            .ToString();
    }

    /// <summary>Checks a license file. No clock is involved: the end date only limits updates. Never throws.</summary>
    public static LicenseVerification Verify(string licenseText, string publicKey, Guid installationId)
    {
        try
        {
            return VerifyCore(licenseText, publicKey, installationId);
        }
        catch (Exception)
        {
            return Invalid("The license file could not be read.");
        }
    }

    private static LicenseVerification VerifyCore(string licenseText, string publicKey, Guid installationId)
    {
        if (string.IsNullOrWhiteSpace(licenseText))
        {
            return Invalid("The license file could not be read.");
        }

        License license = License.Load(licenseText);
        if (!license.VerifySignature(publicKey))
        {
            return Invalid("The license signature is not valid.");
        }

        // Only features set to true unlock anything; other product features (e.g. old limits) are ignored.
        IReadOnlySet<string> features = LicenseFeatures.ToSet(
            license
                .ProductFeatures.GetAll()
                .Where(p => string.Equals(p.Value?.Trim(), LicenseFields.Enabled, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Key)
        );
        string? customer = license.Customer?.Name;
        // Stored as the start of the day after the last day of updates (UTC).
        var updatesUntil = DateOnly.FromDateTime(
            DateTime.SpecifyKind(license.Expiration, DateTimeKind.Utc).AddTicks(-1)
        );

        LicenseVerification Result(LicenseStatus status, string? reason) =>
            new(status, customer, updatesUntil, features, reason);

        if (
            !Guid.TryParse(
                license.AdditionalAttributes.Get(LicenseFields.InstallationId),
                CultureInfo.InvariantCulture,
                out Guid licensed
            ) || licensed != installationId
        )
        {
            return Result(LicenseStatus.WrongInstallation, "The license was made for another installation.");
        }

        return Result(LicenseStatus.Valid, null);
    }

    private static LicenseVerification Invalid(string reason) =>
        new(LicenseStatus.Invalid, null, null, LicenseFeatures.ToSet(null), reason);
}
