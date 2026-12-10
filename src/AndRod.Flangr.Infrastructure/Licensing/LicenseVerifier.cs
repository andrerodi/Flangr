using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Licensing;

namespace AndRod.Flangr.Infrastructure.Licensing;

/// <summary>Checks license files against <paramref name="publicKey"/>; production uses <see cref="LicensePublicKey.Value"/>.</summary>
internal sealed class LicenseVerifier(string publicKey) : ILicenseVerifier
{
    public LicenseVerification Verify(string licenseText, InstallationId installation) =>
        LicenseFile.Verify(licenseText, publicKey, installation.Value);
}
