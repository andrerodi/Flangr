using System.Runtime.CompilerServices;
using AndRod.Flangr.Application.DataPoints;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AndRod.Flangr.Web.TestPlugin;

/// <summary>The settings model of the <c>test-source</c> kind, edited by <see cref="TestSourceForm"/>.</summary>
public sealed class TestSourceSettings
{
    public string Address { get; set; } = "test-host";
}

/// <summary>
/// The <c>test-source</c> kind, settings in <c>TestPlugin_Sources</c>. On, unless config <c>TestPlugin:SourceOff</c>
/// gives a reason to be off; config <c>TestPlugin:SaveWarning</c> is the warning a settings save returns.
/// Added variables are always accepted.
/// </summary>
public sealed class TestSourceKindService(
    TestPluginDbContext db,
    ISharedTransaction shared,
    IConfiguration configuration
) : IDataSourceKindService
{
    public const string PLUGIN_TYPE = "test-source";
    public const string DISPLAY_NAME = "Test source";

    public string PluginType => PLUGIN_TYPE;

    public string DisplayName => DISPLAY_NAME;

    public DataSourceKindState State =>
        configuration["TestPlugin:SourceOff"] is { Length: > 0 } reason
            ? new DataSourceKindState(false, reason)
            : DataSourceKindState.On;

    public bool IsOnWith(string licenseText, Guid installationId) => true;

    public object NewSettings() => new TestSourceSettings();

    public async Task<object?> LoadSettingsAsync(DataSourceId id, CancellationToken ct)
    {
        shared.Join(db);
        TestSource? row = await db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.SourceId == id.Value, ct);
        return row is null ? null : new TestSourceSettings { Address = row.Address };
    }

    public async Task<Result> SaveSettingsAsync(DataSourceId id, object settings, CancellationToken ct)
    {
        TestSourceSettings values = (TestSourceSettings)settings;
        if (string.IsNullOrWhiteSpace(values.Address))
        {
            return Result.Invalid(new ValidationError(nameof(values.Address), "Address is required."));
        }

        shared.Join(db);
        TestSource? row = await db.Sources.SingleOrDefaultAsync(s => s.SourceId == id.Value, ct);
        if (row is null)
        {
            db.Sources.Add(new TestSource { SourceId = id.Value, Address = values.Address });
        }
        else
        {
            row.Address = values.Address;
        }

        await db.SaveChangesAsync(ct);
        return configuration["TestPlugin:SaveWarning"] is { Length: > 0 } warning
            ? Result.SuccessWithMessage(warning)
            : Result.Success();
    }

    public Task<Result> CheckVariablesAsync(
        DataSourceId id,
        IReadOnlyList<DataSourceVariable> variables,
        CancellationToken ct
    ) => Task.FromResult(Result.Success());

    public string Endpoint(object settings) => "test://" + ((TestSourceSettings)settings).Address;

    public Result<IDataSourceConnector> CreateConnector(object settings, IReadOnlyList<DataSourceVariable> variables) =>
        Result.Success(TestConnectorFactory.Create((TestSourceSettings)settings));

    public string DefaultVariableName(DataSourceNode node) => node.Name;
}

/// <summary>Creates <see cref="TestConnector"/>s.</summary>
public static class TestConnectorFactory
{
    public static IDataSourceConnector Create(TestSourceSettings settings) => new TestConnector(DataSourceId.New());
}

/// <summary>A fake connector: connects always, reads nothing, and browses one node <c>a</c>.</summary>
public sealed class TestConnector(DataSourceId sourceId) : IDataSourceConnector
{
    public DataSourceId SourceId { get; } = sourceId;

    public bool IsConnected { get; private set; }

    public Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        IsConnected = true;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<DataPoint>>> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<IReadOnlyList<DataPoint>>.Success([]));

    public async IAsyncEnumerable<DataPoint> SubscribeAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        await Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
        yield break;
    }

    public Task<Result<DataSourceBrowseResult>> BrowseAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Result.Success(
                new DataSourceBrowseResult(
                    [new DataSourceNode("a", "a", DataSourceNodeKind.Variable, "Int32", true, [])],
                    false
                )
            )
        );

    public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(IsConnected ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Not connected."));

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        IsConnected = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        IsConnected = false;
        return ValueTask.CompletedTask;
    }
}
