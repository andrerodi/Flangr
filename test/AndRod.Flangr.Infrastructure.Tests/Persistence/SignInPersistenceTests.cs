using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Persistence.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AndRod.Flangr.Infrastructure.Tests.Persistence;

public sealed class SignInPersistenceTests : IDisposable
{
    private const string AD_PASSWORD = "ad-s3rvice-Pa55";
    private const string OIDC_SECRET = "oidc-cl1ent-S3cret";

    private readonly SqliteDb _db = new();

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignInSettings_RoundTrips()
    {
        SignInSettings original = SignInSettings.CreateDefault();
        Assert.True(original.UpdateSessionLimits(new SessionLimits(TimeSpan.FromHours(2), null)).IsSuccess);
        await using (AppDbContext db = _db.CreateContext())
        {
            db.SignInSettings.Add(original);
            await db.SaveChangesAsync(Ct);
        }

        await using AppDbContext read = _db.CreateContext();
        SignInSettings loaded = await read.SignInSettings.SingleAsync(Ct);

        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal(TimeSpan.FromHours(2), loaded.SessionLimits.IdleTimeout);
        Assert.Null(loaded.SessionLimits.MaxSessionLength);
    }

    [Fact]
    public async Task Migrate_DatabaseWithEnterpriseColumns_KeepsSessionLimits()
    {
        // Own connection: SqliteDb has already applied every migration.
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync(Ct);
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using AppDbContext db = new(options, SqliteDb.DataProtection);
        IMigrator migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261208173052_RemoveLatestSeenTime", Ct);

        Guid id = Guid.CreateVersion7();
        IDataProtector protector = SqliteDb.DataProtection.CreateProtector(SecretValueConverter.PURPOSE);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO SignInSettings (
                Id, Version,
                ActiveDirectory_Enabled, ActiveDirectory_Host, ActiveDirectory_Port, ActiveDirectory_Security,
                ActiveDirectory_SearchBase, ActiveDirectory_ServiceAccount, ActiveDirectory_ServiceAccountPassword,
                ActiveDirectory_Mappings,
                Oidc_Enabled, Oidc_DisplayName, Oidc_Authority, Oidc_ClientId, Oidc_ClientSecret, Oidc_Scopes,
                Oidc_RoleClaim, Oidc_Mappings,
                SessionLimits_IdleTimeout, SessionLimits_MaxSessionLength)
            VALUES (
                {0}, 3,
                1, 'dc.example.local', 636, 'Ldaps', 'DC=example,DC=local', 'svc-flangr', {1}, '[]',
                1, 'Company SSO', 'https://sso.example.com', 'flangr', {2}, 'email', 'groups', '[]',
                '02:00:00', '1.00:00:00');
            """,
            [id, protector.Protect(AD_PASSWORD), protector.Protect(OIDC_SECRET)],
            Ct
        );

        await migrator.MigrateAsync(cancellationToken: Ct);

        SignInSettings loaded = await db.SignInSettings.SingleAsync(Ct);
        Assert.Equal(id, loaded.Id.Value);
        Assert.Equal(TimeSpan.FromHours(2), loaded.SessionLimits.IdleTimeout);
        Assert.Equal(TimeSpan.FromDays(1), loaded.SessionLimits.MaxSessionLength);

        await using System.Data.Common.DbCommand columns = connection.CreateCommand();
        columns.CommandText = "SELECT name FROM pragma_table_info('SignInSettings')";
        List<string> names = [];
        await using (System.Data.Common.DbDataReader reader = await columns.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                names.Add(reader.GetString(0));
            }
        }

        Assert.Equal(
            ["Id", "SessionLimits_IdleTimeout", "SessionLimits_MaxSessionLength", "Version"],
            names.Order(StringComparer.Ordinal)
        );
    }
}
