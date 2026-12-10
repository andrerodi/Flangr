using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Infrastructure.Licensing;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Licensing;

public sealed class StoredLicenseCacheTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Load_NoLicense_HasNullTextAndInstallationId()
    {
        InstallationId id = await _host.InstallationIdAsync();
        StoredLicenseCache cache = _host.Services.GetRequiredService<StoredLicenseCache>();

        await cache.LoadAsync(Ct);

        Assert.Null(cache.Current.Text);
        Assert.Equal(id, cache.Current.InstallationId);
    }

    [Fact]
    public async Task StoreLicense_UpdatesStoredLicense()
    {
        InstallationId id = await _host.InstallationIdAsync();
        StoredLicenseCache cache = _host.Services.GetRequiredService<StoredLicenseCache>();
        await cache.LoadAsync(Ct);
        string text = MediatorTestHost.SignLicense(id, new DateOnly(2027, 12, 31), [LicenseFeatures.EnterpriseSignIn], "Acme");

        await _host.SendAsync(new AndRod.Flangr.Application.Licensing.UploadLicense.UploadLicenseCommand(text));

        Assert.Equal(text, cache.Current.Text);
        Assert.Equal(id, cache.Current.InstallationId);
    }
}
