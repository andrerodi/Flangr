using AndRod.Flangr.Domain.Licensing;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>Checks a license file against the product's public key. Never throws and never uses the network.</summary>
public interface ILicenseVerifier
{
    LicenseVerification Verify(string licenseText, InstallationId installation);
}
