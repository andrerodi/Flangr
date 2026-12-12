using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>The data source kinds plugins registered, and their services. Scoped, like the services.</summary>
public sealed class DataSourceKinds(
    IEnumerable<DataSourceKind> kinds,
    IServiceProvider services,
    IDataSourceKindAvailability availability,
    ILogger<DataSourceKinds> logger
)
{
    /// <summary>The reason a kind is off when its plugin gave none.</summary>
    private const string TurnedOff = "Turned off by its plugin";

    /// <summary>The state of a kind no plugin registered, e.g. its plugin was removed or skipped.</summary>
    public static DataSourceKindState NotInstalled { get; } = new(false, "Plugin not installed");

    /// <summary>Every registered kind that is available, i.e. whose plugin runs.</summary>
    public IReadOnlyList<DataSourceKind> All { get; } = [.. kinds.Where(availability.IsAvailable)];

    /// <summary>The service of a kind, or <c>null</c> if no plugin registered it.</summary>
    public IDataSourceKindService? Service(string pluginType) =>
        All.Any(k => k.PluginType == pluginType)
            ? services.GetKeyedService<IDataSourceKindService>(pluginType)
            : null;

    /// <summary>
    /// The state of a kind, as shown to users: <see cref="DataSourceKindState.On"/> whenever the kind is on, whatever
    /// reason it gave, so a changed text never counts as a change; the reason <c>Turned off by its plugin</c> if it is off
    /// and gave none; <see cref="NotInstalled"/> if no plugin registered it, or if its service cannot be resolved or
    /// its state throws (logged), so one broken plugin never stops the other sources.
    /// </summary>
    public DataSourceKindState StateOf(string pluginType)
    {
        DataSourceKindState? state;

        try
        {
            state = Service(pluginType)?.State;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The state of data source kind {PluginType} could not be read.", pluginType);
            return NotInstalled;
        }

        return state switch
        {
            null => NotInstalled,
            { IsOn: true } => DataSourceKindState.On,
            { Reason: null } => new DataSourceKindState(false, TurnedOff),
            _ => state,
        };
    }

    /// <summary>
    /// The state of the kind of <paramref name="source"/>: <see cref="DataSourceKindState.On"/> for core sources, and
    /// <see cref="StateOf(string)"/> for plugin sources.
    /// </summary>
    public DataSourceKindState StateOf(DataSource source) =>
        source is PluginDataSource plugin ? StateOf(plugin.PluginType) : DataSourceKindState.On;
}
