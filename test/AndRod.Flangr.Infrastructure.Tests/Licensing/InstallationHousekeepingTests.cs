using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Infrastructure.Tests.Licensing;

/// <summary>The startup creation of the installation, over a real database.</summary>
public sealed class InstallationHousekeepingTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new();
    private readonly InstallationHousekeeping _housekeeping;

    public InstallationHousekeepingTests()
    {
        _housekeeping = new InstallationHousekeeping(_host.Scopes);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Start_CreatesTheInstallationOnce()
    {
        await _housekeeping.StartAsync(Ct);
        await _housekeeping.StartAsync(Ct);

        await using AppDbContext db = _host.Db.CreateContext();
        Assert.Single(await db.Installations.ToListAsync(Ct));
    }
}
