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

    private static async Task<long> CountAsync(SqliteConnection connection, string fromAndWhere)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {fromAndWhere}";
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
