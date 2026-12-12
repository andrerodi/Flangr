using System.Data.Common;
using System.Security.Cryptography;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Secret = AndRod.Flangr.Base.Domain.ValueObjects.Secret;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Persistence;

public sealed class EnterprisePersistenceTests : IAsyncDisposable
{
    private const string AD_PASSWORD = "ad-s3rvice-Pa55";
    private const string OIDC_SECRET = "oidc-cl1ent-S3cret";

    private readonly EnterpriseTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static EnterpriseSignInSettings NewSettings()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();
        Assert.True(
            settings
                .UpdateActiveDirectory(
                    new ActiveDirectorySettings(
                        true,
                        "dc.example.local",
                        636,
                        DirectorySecurity.Ldaps,
                        "DC=example,DC=local",
                        "svc-flangr",
                        Secret.Create(AD_PASSWORD).Value,
                        [new GroupRoleMapping("Operators", Role.Engineer), new GroupRoleMapping("Admins", Role.Admin)]
                    )
                )
                .IsSuccess
        );
        Assert.True(
            settings
                .UpdateOidc(
                    new OidcSettings(
                        true,
                        "Company SSO",
                        "https://sso.example.com",
                        "flangr",
                        Secret.Create(OIDC_SECRET).Value,
                        "email",
                        "groups",
                        [new GroupRoleMapping("viewers", Role.Viewer)]
                    )
                )
                .IsSuccess
        );
        return settings;
    }

    private async Task SaveAsync(EnterpriseSignInSettings settings)
    {
        await using EnterpriseSignInDbContext db = _host.CreateContext();
        db.Settings.Add(settings);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Settings_RoundTrip()
    {
        EnterpriseSignInSettings original = NewSettings();
        await SaveAsync(original);

        await using EnterpriseSignInDbContext db = _host.CreateContext();
        EnterpriseSignInSettings loaded = await db.Settings.SingleAsync(Ct);

        Assert.Equal(original.Id, loaded.Id);
        ActiveDirectorySettings ad = loaded.ActiveDirectory;
        Assert.True(ad.Enabled);
        Assert.Equal("dc.example.local", ad.Host);
        Assert.Equal(636, ad.Port);
        Assert.Equal(DirectorySecurity.Ldaps, ad.Security);
        Assert.Equal("DC=example,DC=local", ad.SearchBase);
        Assert.Equal("svc-flangr", ad.ServiceAccount);
        Assert.Equal(AD_PASSWORD, ad.ServiceAccountPassword.Value);
        Assert.Equal(
            [new GroupRoleMapping("Operators", Role.Engineer), new GroupRoleMapping("Admins", Role.Admin)],
            ad.Mappings
        );

        OidcSettings oidc = loaded.Oidc;
        Assert.True(oidc.Enabled);
        Assert.Equal("Company SSO", oidc.DisplayName);
        Assert.Equal("https://sso.example.com", oidc.Authority);
        Assert.Equal("flangr", oidc.ClientId);
        Assert.Equal(OIDC_SECRET, oidc.ClientSecret.Value);
        Assert.Equal("email", oidc.Scopes);
        Assert.Equal("groups", oidc.RoleClaim);
        Assert.Equal([new GroupRoleMapping("viewers", Role.Viewer)], oidc.Mappings);
    }

    [Fact]
    public async Task Settings_SecretsAreEncryptedAtRest()
    {
        await SaveAsync(NewSettings());

        await using EnterpriseSignInDbContext db = _host.CreateContext();
        string table = db.Model.FindEntityType(typeof(EnterpriseSignInSettings))!.GetTableName()!;
        // The in-memory database lives on the host's connection, so read through the context's own.
        DbConnection shared = db.Database.GetDbConnection();
        await using DbCommand command = shared.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\"";
        await using DbDataReader reader = await command.ExecuteReaderAsync(Ct);

        Assert.True(await reader.ReadAsync(Ct));
        List<string> raw = [];
        for (int i = 0; i < reader.FieldCount; i++)
        {
            raw.Add(Convert.ToString(reader.GetValue(i)) ?? string.Empty);
        }

        string row = string.Join("|", raw);
        Assert.DoesNotContain(AD_PASSWORD, row);
        Assert.DoesNotContain(OIDC_SECRET, row);
        Assert.Contains("svc-flangr", row);
    }

    [Fact]
    public async Task Secrets_CannotBeReadWithADifferentKeyRing()
    {
        await SaveAsync(NewSettings());

        await using EnterpriseSignInDbContext db = _host.CreateContext(new EphemeralDataProtectionProvider());

        await Assert.ThrowsAnyAsync<CryptographicException>(() => db.Settings.SingleAsync(Ct));
    }

    [Fact]
    public void ContextsWithTheSameProvider_ShareOneModel()
    {
        using EnterpriseSignInDbContext first = _host.CreateContext();
        using EnterpriseSignInDbContext second = _host.CreateContext();

        Assert.Same(first.Model, second.Model);
    }

    [Fact]
    public void ContextsWithDifferentProviders_DoNotShareAModel()
    {
        using EnterpriseSignInDbContext first = _host.CreateContext();
        using EnterpriseSignInDbContext second = _host.CreateContext(new EphemeralDataProtectionProvider());

        Assert.NotSame(first.Model, second.Model);
    }

    [Fact]
    public async Task Migrate_TwiceOnSameDatabase_IsNoOp()
    {
        string folder = Directory.CreateTempSubdirectory("flangr-ent-").FullName;
        string connection = $"Data Source={Path.Combine(folder, "flangr.db")};Pooling=False";
        try
        {
            // The core and the plugin share one SQLite file, each with its own migrations history.
            await MigrateBothAsync(connection);
            await using (EnterpriseSignInDbContext db = PluginContext(connection))
            {
                db.Settings.Add(NewSettings());
                await db.SaveChangesAsync(Ct);
            }

            await MigrateBothAsync(connection);

            await using (AppDbContext core = CoreContext(connection))
            {
                Assert.Empty(await core.Database.GetPendingMigrationsAsync(Ct));
            }

            await using (EnterpriseSignInDbContext plugin = PluginContext(connection))
            {
                Assert.Empty(await plugin.Database.GetPendingMigrationsAsync(Ct));
                Assert.Equal(
                    ["EnterpriseSignInInitial"],
                    (await plugin.Database.GetAppliedMigrationsAsync(Ct)).Select(m => m[(m.IndexOf('_') + 1)..])
                );
                Assert.Equal(AD_PASSWORD, (await plugin.Settings.SingleAsync(Ct)).ActiveDirectory.ServiceAccountPassword.Value);
            }

            await using SqliteConnection raw = new(connection);
            await raw.OpenAsync(Ct);
            await using SqliteCommand tables = raw.CreateCommand();
            tables.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE '\\_\\_%' ESCAPE '\\'";
            List<string> history = [];
            await using (SqliteDataReader reader = await tables.ExecuteReaderAsync(Ct))
            {
                while (await reader.ReadAsync(Ct))
                {
                    history.Add(reader.GetString(0));
                }
            }

            Assert.Contains("__EFMigrationsHistory", history);
            Assert.Contains(EnterpriseSignInDbContext.HISTORY_TABLE, history);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task MigrateBothAsync(string connection)
    {
        await using (AppDbContext core = CoreContext(connection))
        {
            await core.Database.MigrateAsync(Ct);
        }

        await using EnterpriseSignInDbContext plugin = PluginContext(connection);
        await plugin.Database.MigrateAsync(Ct);
    }

    private static AppDbContext CoreContext(string connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options, EnterpriseTestHost.DataProtection);

    private static EnterpriseSignInDbContext PluginContext(string connection) =>
        new(
            new DbContextOptionsBuilder<EnterpriseSignInDbContext>()
                .UseSqlite(connection, x => x.MigrationsHistoryTable(EnterpriseSignInDbContext.HISTORY_TABLE))
                .Options,
            EnterpriseTestHost.DataProtection
        );
}
