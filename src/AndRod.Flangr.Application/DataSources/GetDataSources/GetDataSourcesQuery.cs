using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.GetDataSources;

/// <summary>Lists all data sources for the node board, ordered by name.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetDataSourcesQuery : IQuery<IReadOnlyList<DataSourceSummary>>;

/// <summary>A data source as listed on the node board.</summary>
/// <param name="Kind">
/// The protocol, for display: <see cref="CoreDataSourceKinds.OPC_UA"/>, or for a plugin source the kind's display
/// name, or <c>Unknown plugin (type)</c> if no plugin registers the kind.
/// </param>
/// <param name="Endpoint">Where it connects to, e.g. <c>opc.tcp://plc:4840</c>.</param>
/// <param name="RouteNames">The routes that read from it; it cannot be deleted while there are any.</param>
/// <param name="Unavailable">
/// <c>null</c> if the source is read; otherwise why not: <c>Plugin not installed</c>, <c>Turned off by its plugin</c> or the
/// plugin's own reason. Such a source cannot be edited, but can be deleted.
/// </param>
/// <param name="PluginType">
/// The key of the kind of a plugin source, to find its kind and dialogs by; <c>null</c> for a core source.
/// </param>
public sealed record DataSourceSummary(
    DataSourceId Id,
    string Name,
    string Kind,
    string Endpoint,
    int VariableCount,
    IReadOnlyList<string> RouteNames,
    string? Unavailable = null,
    string? PluginType = null
);

/// <summary>The values of <see cref="DataSourceSummary.Kind"/>.</summary>
public static class CoreDataSourceKinds
{
    public const string OPC_UA = "OPC UA";
}
