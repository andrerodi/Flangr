using AndRod.Flangr.Domain.Licensing;
using Standard.Licensing;

namespace AndRod.Flangr.Licensing.Tests;

public sealed class LicenseFileTests
{
    private const string Pass = "test-pass";
    private static readonly LicenseKeyPair Keys = LicenseKeys.Generate(Pass);
    private static readonly LicenseKeyPair OtherKeys = LicenseKeys.Generate(Pass);
    private static readonly Guid Installation = Guid.NewGuid();
    private static readonly DateOnly UpdatesUntil = new(2027, 12, 31);

    private static string Sign(DateOnly? updatesUntil = null, params string[] features) =>
        LicenseFile.Sign(
            new LicenseRequest(
                "ACME",
                "a@acme.test",
                Installation,
                updatesUntil ?? UpdatesUntil,
                features.Length == 0 ? [LicenseFeatures.EnterpriseSignIn] : features
            ),
            Keys.EncryptedPrivateKey,
            Pass
        );

    [Fact]
    public void SignThenVerify_RoundTripsFeaturesAndUpdatesUntil()
    {
        LicenseVerification result = LicenseFile.Verify(
            Sign(UpdatesUntil, LicenseFeatures.EnterpriseSignIn),
            Keys.PublicKey,
            Installation
        );

        Assert.Equal(LicenseStatus.Valid, result.Status);
        Assert.Equal("ACME", result.Customer);
        Assert.Equal(UpdatesUntil, result.UpdatesUntil);
        Assert.True(result.Features.SetEquals([LicenseFeatures.EnterpriseSignIn]));
    }

    [Fact]
    public void Verify_IsValidLongAfterTheUpdatesDate()
    {
        LicenseVerification result = LicenseFile.Verify(Sign(new DateOnly(2020, 1, 1)), Keys.PublicKey, Installation);

        Assert.Equal(LicenseStatus.Valid, result.Status);
        Assert.Equal(new DateOnly(2020, 1, 1), result.UpdatesUntil);
    }

    [Fact]
    public void Verify_WrongInstallation()
    {
        LicenseVerification result = LicenseFile.Verify(Sign(), Keys.PublicKey, Guid.NewGuid());

        Assert.Equal(LicenseStatus.WrongInstallation, result.Status);
        Assert.Equal("ACME", result.Customer);
        Assert.Equal("The license was made for another installation.", result.Reason);
    }

    [Fact]
    public void Verify_TamperedText_IsInvalid()
    {
        string text = Sign().Replace(LicenseFeatures.EnterpriseSignIn, "EnterpriseSignOn", StringComparison.Ordinal);

        LicenseVerification result = LicenseFile.Verify(text, Keys.PublicKey, Installation);

        Assert.Equal(LicenseStatus.Invalid, result.Status);
        Assert.Empty(result.Features);
    }

    [Fact]
    public void Verify_TamperedUpdatesDate_IsInvalid()
    {
        // Expiration is stored as the day after "updates until".
        string text = Sign(UpdatesUntil).Replace("Sat, 01 Jan 2028", "Tue, 01 Jan 2030", StringComparison.Ordinal);
        Assert.Contains("01 Jan 2030", text, StringComparison.Ordinal);

        LicenseVerification result = LicenseFile.Verify(text, Keys.PublicKey, Installation);

        Assert.Equal(LicenseStatus.Invalid, result.Status);
    }

    [Fact]
    public void Verify_OtherPublicKey_IsInvalid() =>
        Assert.Equal(LicenseStatus.Invalid, LicenseFile.Verify(Sign(), OtherKeys.PublicKey, Installation).Status);

    [Theory]
    [InlineData("not xml")]
    [InlineData("")]
    public void Verify_Garbage_IsInvalid(string text) =>
        Assert.Equal(LicenseStatus.Invalid, LicenseFile.Verify(text, Keys.PublicKey, Installation).Status);

    [Fact]
    public void Verify_KeepsUnknownFeatures()
    {
        LicenseVerification result = LicenseFile.Verify(
            Sign(UpdatesUntil, LicenseFeatures.EnterpriseSignIn, "Foo"),
            Keys.PublicKey,
            Installation
        );

        Assert.Equal(LicenseStatus.Valid, result.Status);
        Assert.True(result.Features.SetEquals([LicenseFeatures.EnterpriseSignIn, "Foo"]));
    }

    [Fact]
    public void Verify_IgnoresFeaturesThatAreNotTrue()
    {
        // A license of the old format: limits as product features, no feature set to true.
        string text = License
            .New()
            .WithUniqueIdentifier(Guid.NewGuid())
            .As(LicenseType.Standard)
            .ExpiresAt(new DateTime(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc))
            .LicensedTo(c => c.Name = "ACME")
            .WithProductFeatures(new Dictionary<string, string> { ["MaxTags"] = "1000" })
            .WithAdditionalAttributes(
                new Dictionary<string, string> { [LicenseFields.InstallationId] = Installation.ToString("D") }
            )
            .CreateAndSignWithPrivateKey(Keys.EncryptedPrivateKey, Pass)
            .ToString();

        LicenseVerification result = LicenseFile.Verify(text, Keys.PublicKey, Installation);

        Assert.Equal(LicenseStatus.Valid, result.Status);
        Assert.Empty(result.Features);
    }

    [Fact]
    public void Sign_RefusesNoFeatures() =>
        Assert.Throws<ArgumentException>(() =>
            LicenseFile.Sign(
                new LicenseRequest("ACME", null, Installation, UpdatesUntil, []),
                Keys.EncryptedPrivateKey,
                Pass
            )
        );

    [Fact]
    public void Sign_WrongPassphrase_Throws() =>
        Assert.ThrowsAny<Exception>(() =>
            LicenseFile.Sign(
                new LicenseRequest("ACME", null, Installation, UpdatesUntil, [LicenseFeatures.EnterpriseSignIn]),
                Keys.EncryptedPrivateKey,
                "wrong"
            )
        );
}
