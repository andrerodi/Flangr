using AndRod.Flangr.Domain.Licensing;

namespace AndRod.Flangr.Domain.Tests.Licensing;

public class LicenseVerificationTests
{
    private static readonly DateOnly UpdatesUntil = new(2027, 12, 31);

    private static LicenseVerification Verified(LicenseStatus status, params string[] features) =>
        new(status, "ACME", UpdatesUntil, new HashSet<string>(features, StringComparer.OrdinalIgnoreCase), null);

    [Fact]
    public void Unlocks_WhenBuiltOnTheLastDay()
    {
        LicenseVerification license = Verified(LicenseStatus.Valid, LicenseFeatures.EnterpriseSignIn);

        Assert.True(license.Unlocks(LicenseFeatures.EnterpriseSignIn, new DateOnly(2027, 12, 31)));
    }

    [Fact]
    public void Unlocks_NotWhenBuiltTheDayAfter()
    {
        LicenseVerification license = Verified(LicenseStatus.Valid, LicenseFeatures.EnterpriseSignIn);

        Assert.False(license.Unlocks(LicenseFeatures.EnterpriseSignIn, new DateOnly(2028, 1, 1)));
    }

    [Fact]
    public void Unlocks_NotForAFeatureNotInTheLicense()
    {
        LicenseVerification license = Verified(LicenseStatus.Valid, LicenseFeatures.EnterpriseSignIn);

        Assert.False(license.Unlocks(LicenseFeatures.Audit, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Unlocks_IgnoresCase()
    {
        LicenseVerification license = new(
            LicenseStatus.Valid,
            "ACME",
            UpdatesUntil,
            new HashSet<string> { "enterprisesignin" },
            null
        );

        Assert.True(license.Unlocks(LicenseFeatures.EnterpriseSignIn, new DateOnly(2027, 1, 1)));
    }

    [Theory]
    [InlineData(LicenseStatus.WrongInstallation)]
    [InlineData(LicenseStatus.Invalid)]
    [InlineData(LicenseStatus.None)]
    public void Unlocks_NeverWhenNotValid(LicenseStatus status)
    {
        LicenseVerification license = Verified(status, LicenseFeatures.EnterpriseSignIn);

        Assert.False(license.Unlocks(LicenseFeatures.EnterpriseSignIn, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void DisplayNameOf_KnownAndUnknown()
    {
        Assert.Equal(
            "Enterprise sign-in (Active Directory and SSO)",
            LicenseFeatures.DisplayNameOf(LicenseFeatures.EnterpriseSignIn)
        );
        Assert.Equal("Foo", LicenseFeatures.DisplayNameOf("Foo"));
    }

    [Fact]
    public void With_Features_StillIgnoresCase()
    {
        LicenseVerification license = Verified(LicenseStatus.Valid) with
        {
            Features = new HashSet<string> { "enterprisesignin" },
        };

        Assert.Contains(LicenseFeatures.EnterpriseSignIn, license.Features);
    }
}
