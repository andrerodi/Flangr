using AndRod.Flangr.Base.Domain.ValueObjects;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AndRod.Flangr.Infrastructure.Tests.Persistence;

public sealed class LicensingPersistenceTests : IDisposable
{
    private readonly SqliteDb _db = new();

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OpcUaDataSource NewSource() =>
        OpcUaDataSource.Create(
            "Line 1",
            OpcUaDataSourceConfiguration.Create(
                new Uri("opc.tcp://plc-01.local:4840"),
                "Basic256Sha256",
                "operator",
                Secret.Create("s3cret").Value
            )
        );

    [Fact]
    public async Task Installation_RoundTrips()
    {
        Installation original = Installation.Create();
        original.StoreLicense("<License>\n  long text\n</License>");
        await using (AppDbContext write = _db.CreateContext())
        {
            write.Installations.Add(original);
            await write.SaveChangesAsync(Ct);
        }

        await using AppDbContext db = _db.CreateContext();
        Installation loaded = await db.Installations.SingleAsync(Ct);

        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal("<License>\n  long text\n</License>", loaded.LicenseText);
    }
}
