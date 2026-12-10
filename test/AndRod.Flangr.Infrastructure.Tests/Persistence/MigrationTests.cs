using AndRod.Flangr.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AndRod.Flangr.Domain.Routes;

namespace AndRod.Flangr.Infrastructure.Tests.Persistence;

public sealed class MigrationTests : IDisposable
{
    private readonly SqliteDb _db = new();

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// Fails when the model was changed without a migration. Add one with
    /// <c>dotnet dotnet-ef migrations add &lt;Name&gt; --project src/AndRod.Flangr.Infrastructure --context AppDbContext --output-dir Persistence/Migrations</c>.
    /// </summary>
    [Fact]
    public void Model_HasNoChangesWithoutAMigration()
    {
        using AppDbContext db = _db.CreateContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Migrate_AppliesEveryMigration()
    {
        using AppDbContext db = _db.CreateContext();

        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Equal(db.Database.GetMigrations(), db.Database.GetAppliedMigrations());
    }

    [Fact]
    public async Task Migrate_CopiesEachRoutesSourceIntoRouteSources()
    {
        // Own connection: SqliteDb has already applied every migration.
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using AppDbContext db = new(options, SqliteDb.DataProtection);
        IMigrator migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("20261123233620_AddS7PlusDataSources", TestContext.Current.CancellationToken);

        Guid sourceId = Guid.CreateVersion7();
        Guid targetId = Guid.CreateVersion7();
        Guid routeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO DataSources (Id, Name, SourceType, Version) VALUES ({0}, 'Line 1', 'OpcUa', 0);
            INSERT INTO DataTargets (Id, Name, TargetType, Version) VALUES ({1}, 'Broker', 'Mqtt', 0);
            INSERT INTO Routes (Id, Name, SourceId, Version) VALUES ({2}, 'Line 1 to broker', {0}, 0);
            INSERT INTO RouteTarget (Id, TargetId, RouteId) VALUES ({3}, {1}, {2});
            """,
            [sourceId, targetId, routeId, Guid.CreateVersion7()],
            TestContext.Current.CancellationToken
        );

        await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);

        Route route = await db.Routes.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(sourceId, route.Sources.Single().SourceId.Value);
        Assert.Equal(targetId, route.Targets.Single().TargetId.Value);
    }

    [Fact]
    public async Task Migration_removes_s7_sources_with_variables_and_route_links()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using AppDbContext db = new(options, SqliteDb.DataProtection);
        IMigrator migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("20261208215339_RemoveEnterpriseSignIn", TestContext.Current.CancellationToken);

        Guid s7 = Guid.CreateVersion7();
        Guid opc = Guid.CreateVersion7();
        Guid s7Config = Guid.CreateVersion7();
        Guid opcConfig = Guid.CreateVersion7();
        Guid s7Var = Guid.CreateVersion7();
        Guid routeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO DataSources (Id, Name, SourceType, Version) VALUES ({0}, 'PLC', 'S7Plus', 0);
            INSERT INTO DataSources (Id, Name, SourceType, Version) VALUES ({1}, 'Line 1', 'OpcUa', 0);
            INSERT INTO DataSourceConfiguration (Id, DataSourceId, ConfigurationType, Host, SecurityMode, UserName, Password, PollInterval, MaxPollInterval)
                VALUES ({2}, {0}, 'S7Plus', 'plc', 'Tls', '', '', 1, 2);
            INSERT INTO DataSourceConfiguration (Id, DataSourceId, ConfigurationType, EndpointUrl, SecurityPolicy, UserName, Password)
                VALUES ({3}, {1}, 'OpcUa', 'opc.tcp://x:4840', 'None', '', '');
            INSERT INTO DataSourceVariable (Id, DataSourceId, EndpointType, Path, Name) VALUES ({4}, {0}, 'S7Plus', 'db.a', 'a');
            INSERT INTO Routes (Id, Name, Version) VALUES ({5}, 'R', 0);
            INSERT INTO RouteSources (Id, SourceId, RouteId) VALUES ({6}, {0}, {5});
            INSERT INTO RouteSources (Id, SourceId, RouteId) VALUES ({7}, {1}, {5});
            """,
            [s7, opc, s7Config, opcConfig, s7Var, routeId, Guid.CreateVersion7(), Guid.CreateVersion7()],
            TestContext.Current.CancellationToken
        );

        await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, await CountAsync(connection, "DataSources WHERE SourceType = 'S7Plus'"));
        Assert.Equal(0, await CountAsync(connection, "DataSourceConfiguration WHERE ConfigurationType = 'S7Plus'"));
        Assert.Equal(0, await CountAsync(connection, "DataSourceVariable"));
        Assert.Equal(1, await CountAsync(connection, "RouteSources"));
        Assert.Equal(1, await CountAsync(connection, "DataSources WHERE SourceType = 'OpcUa'"));
        Assert.Equal(1, await CountAsync(connection, "DataSourceConfiguration WHERE ConfigurationType = 'OpcUa'"));
    }

    private static async Task<long> CountAsync(SqliteConnection connection, string fromAndWhere)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {fromAndWhere}";
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
