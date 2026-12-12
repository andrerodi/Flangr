using AndRod.Flangr.Web.Testing;
using AndRod.Flangr.Web.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Plugins;

/// <summary>A plugin keeps its own tables and migrations history in the gateway's database.</summary>
public sealed class PluginDatabaseTests : IDisposable
{
    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private WebApplicationFactory<Program> WithPlugin(AppFactory factory)
    {
        _plugins.AddTestPlugin();
        return factory.WithWebHostBuilder(b => b.UseSetting("Plugins:Directory", _plugins.Root));
    }

    // Create and AddTestSources.
    private const long TEST_PLUGIN_MIGRATIONS = 2;

    private static long Count(string databasePath, string sql)
    {
        using SqliteConnection connection = new($"Data Source={databasePath};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public async Task PluginTables_AreCreatedInTheAppDatabase()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);

        string notes = await app
            .CreateClient()
            .GetStringAsync("/test-plugin/notes", TestContext.Current.CancellationToken);

        Assert.Equal("0", notes);
        Assert.Equal(
            1,
            Count(factory.DatabasePath, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'TestPlugin_Notes'")
        );
        Assert.Equal(
            1,
            Count(factory.DatabasePath, "SELECT COUNT(*) FROM sqlite_master WHERE name = '__TestPluginMigrationsHistory'")
        );
    }

    [Fact]
    public async Task PluginMigrations_StayOutOfTheCoreHistory()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        await app.CreateClient().GetAsync("/test-plugin/ping", TestContext.Current.CancellationToken);

        Assert.Equal(
            0,
            Count(factory.DatabasePath, "SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId LIKE '%\\_Create' ESCAPE '\\'")
        );
        Assert.Equal(
            TEST_PLUGIN_MIGRATIONS,
            Count(factory.DatabasePath, "SELECT COUNT(*) FROM __TestPluginMigrationsHistory")
        );
    }

    [Fact]
    public async Task SecondStart_DoesNotMigrateAgain()
    {
        using AppFactory factory = new();
        using (WebApplicationFactory<Program> first = WithPlugin(factory))
        {
            await first.CreateClient().GetAsync("/test-plugin/ping", TestContext.Current.CancellationToken);
        }

        using WebApplicationFactory<Program> second = factory.WithWebHostBuilder(b =>
            b.UseSetting("Plugins:Directory", _plugins.Root)
        );
        string notes = await second
            .CreateClient()
            .GetStringAsync("/test-plugin/notes", TestContext.Current.CancellationToken);

        Assert.Equal("0", notes);
        PluginEntry entry = Assert.Single(second.Services.GetRequiredService<PluginCatalog>().Entries);
        Assert.Equal(PluginState.Running, entry.State);
        Assert.Equal(
            TEST_PLUGIN_MIGRATIONS,
            Count(factory.DatabasePath, "SELECT COUNT(*) FROM __TestPluginMigrationsHistory")
        );
    }
}
