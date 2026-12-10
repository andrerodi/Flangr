using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Web.Testing;
using Ardalis.Result;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Plugins;

/// <summary>A plugin adds a data source kind whose settings live in its own table, next to the core row.</summary>
public sealed class PluginDataSourceKindTests : IDisposable
{
    private const string TEST_SOURCE = "test-source";

    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private WebApplicationFactory<Program> WithPlugin(AppFactory factory)
    {
        _plugins.AddTestPlugin();
        return factory.WithWebHostBuilder(b => b.UseSetting("Plugins:Directory", _plugins.Root));
    }

    private static long Count(string databasePath, string sql)
    {
        using SqliteConnection connection = new($"Data Source={databasePath};Pooling=False;Foreign Keys=True");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public void Registered_kind_is_listed()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        using IServiceScope scope = app.Services.CreateScope();
        DataSourceKinds kinds = scope.ServiceProvider.GetRequiredService<DataSourceKinds>();

        DataSourceKind kind = Assert.Single(kinds.All, k => k.PluginType == TEST_SOURCE);
        Assert.Equal("Test source", kind.DisplayName);
        Assert.Equal(DataSourceKindState.On, kinds.StateOf(TEST_SOURCE));
        Assert.Equal(TEST_SOURCE, kinds.Service(TEST_SOURCE)?.PluginType);
    }

    [Fact]
    public void Unknown_type_state_is_plugin_not_installed()
    {
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        using IServiceScope scope = app.Services.CreateScope();
        DataSourceKinds kinds = scope.ServiceProvider.GetRequiredService<DataSourceKinds>();

        Assert.Equal(new DataSourceKindState(false, "Plugin not installed"), kinds.StateOf("unknown"));
        Assert.Null(kinds.Service("unknown"));
    }

    [Fact]
    public async Task Settings_save_joins_command_transaction()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        using (IServiceScope scope = app.Services.CreateScope())
        {
            IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            IDataSourceKindService service = scope
                .ServiceProvider.GetRequiredService<DataSourceKinds>()
                .Service(TEST_SOURCE)!;

            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);
            PluginDataSource source = PluginDataSource.Create("Plant", TEST_SOURCE).Value;
            db.DataSources.Add(source);
            await db.SaveChangesAsync(ct);

            Result saved = await service.SaveSettingsAsync(source.Id, service.NewSettings(), ct);

            Assert.True(saved.IsSuccess, string.Join(", ", saved.Errors));
            Assert.NotNull(await service.LoadSettingsAsync(source.Id, ct));
            await transaction.RollbackAsync(ct);
        }

        Assert.Equal(0, Count(factory.DatabasePath, "SELECT COUNT(*) FROM DataSources"));
        Assert.Equal(0, Count(factory.DatabasePath, "SELECT COUNT(*) FROM TestPlugin_Sources"));
    }

    [Fact]
    public async Task Deleting_core_row_cascades_to_plugin_settings()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using AppFactory factory = new();
        using WebApplicationFactory<Program> app = WithPlugin(factory);
        using (IServiceScope scope = app.Services.CreateScope())
        {
            IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            IDataSourceKindService service = scope
                .ServiceProvider.GetRequiredService<DataSourceKinds>()
                .Service(TEST_SOURCE)!;
            PluginDataSource source = PluginDataSource.Create("Plant", TEST_SOURCE).Value;
            db.DataSources.Add(source);
            await db.SaveChangesAsync(ct);

            Result saved = await service.SaveSettingsAsync(source.Id, service.NewSettings(), ct);
            Assert.True(saved.IsSuccess, string.Join(", ", saved.Errors));
        }

        Assert.Equal(1, Count(factory.DatabasePath, "SELECT COUNT(*) FROM TestPlugin_Sources"));

        // Raw SQL, as with the plugin uninstalled: the database itself removes the plugin's row.
        Count(factory.DatabasePath, "DELETE FROM DataSources; SELECT changes()");

        Assert.Equal(0, Count(factory.DatabasePath, "SELECT COUNT(*) FROM DataSources"));
        Assert.Equal(0, Count(factory.DatabasePath, "SELECT COUNT(*) FROM TestPlugin_Sources"));
    }

    [Fact]
    public void Kind_of_plugin_that_failed_in_initialize_is_not_listed_and_not_installed()
    {
        using AppFactory factory = new();
        _plugins.AddTestPlugin();
        using WebApplicationFactory<Program> app = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", _plugins.Root);
            b.UseSetting("TestPlugin:ThrowIn", "Initialize");
        });
        using IServiceScope scope = app.Services.CreateScope();
        DataSourceKinds kinds = scope.ServiceProvider.GetRequiredService<DataSourceKinds>();

        Assert.DoesNotContain(kinds.All, k => k.PluginType == TEST_SOURCE);
        Assert.Equal(new DataSourceKindState(false, "Plugin not installed"), kinds.StateOf(TEST_SOURCE));
    }
}
