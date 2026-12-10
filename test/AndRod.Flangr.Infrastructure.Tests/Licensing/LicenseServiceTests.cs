using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Infrastructure.Licensing;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Infrastructure.Tests.Licensing;

/// <summary>The real license state over a real database, with a test key pair.</summary>
public sealed class LicenseServiceTests : IAsyncDisposable
{
    private static readonly string[] Licensed = [LicenseFeatures.EnterpriseSignIn];

    private readonly MediatorTestHost _host = new();
    private readonly LicenseService _license;

    public LicenseServiceTests()
    {
        _license = _host.CreateLicenseService();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task StoreLicenseAsync(string licenseText)
    {
        await using AppDbContext db = _host.Db.CreateContext();
        Installation installation = await db.Installations.SingleAsync(Ct);
        installation.StoreLicense(licenseText);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Stores the installation, as the housekeeping does at start.</summary>
    private InstallationId SeedInstallation()
    {
        Installation installation = Installation.Create();
        _host.Seed(installation);
        return installation.Id;
    }

    [Fact]
    public async Task Status_NoLicense_IsNoneWithoutFeatures()
    {
        InstallationId id = SeedInstallation();

        LicenseInfo info = await _license.GetAsync(Ct);

        Assert.Equal(LicenseStatus.None, info.Status);
        Assert.Empty(info.Features);
        Assert.Null(info.UpdatesUntil);
        Assert.Equal(id, info.InstallationId);
    }

    [Fact]
    public async Task Status_WithoutInstallation_FailsAndCreatesNone()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _license.GetAsync(Ct));

        await using AppDbContext db = _host.Db.CreateContext();
        Assert.Equal(0, await db.Installations.CountAsync(Ct));
    }

    [Fact]
    public async Task Status_ValidLicense_HasItsFeatures()
    {
        InstallationId id = SeedInstallation();
        await StoreLicenseAsync(MediatorTestHost.SignLicense(id, new DateOnly(2027, 12, 31), Licensed, "Acme"));
        _license.Invalidate();

        LicenseInfo info = await _license.GetAsync(Ct);

        Assert.Equal(LicenseStatus.Valid, info.Status);
        Assert.Equal("Acme", info.Customer);
        Assert.Equal(new DateOnly(2027, 12, 31), info.UpdatesUntil);
        Assert.True(info.Features.SetEquals(Licensed));
    }

    [Fact]
    public async Task GetAsync_KeepsStateUntilInvalidated()
    {
        InstallationId id = SeedInstallation();
        await _license.GetAsync(Ct);
        await StoreLicenseAsync(MediatorTestHost.SignLicense(id, new DateOnly(2027, 12, 31), Licensed));

        Assert.Equal(LicenseStatus.None, (await _license.GetAsync(Ct)).Status);
        _license.Invalidate();
        Assert.Equal(LicenseStatus.Valid, (await _license.GetAsync(Ct)).Status);
    }

    [Fact]
    public void CompiledPublicKey_RejectsALicenseSignedWithAnotherKey()
    {
        InstallationId id = InstallationId.New();
        string license = MediatorTestHost.SignLicense(id, new DateOnly(2027, 12, 31), Licensed);

        LicenseVerification verification = new LicenseVerifier(LicensePublicKey.Value).Verify(license, id);

        Assert.Equal(LicenseStatus.Invalid, verification.Status);
    }
}
