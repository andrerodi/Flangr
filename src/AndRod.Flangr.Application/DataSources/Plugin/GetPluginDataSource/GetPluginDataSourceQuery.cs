using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.DataSources.OpcUa.GetOpcUaDataSource;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.Plugin.GetPluginDataSource;

/// <summary>Gets a plugin data source to edit it. Invalid if its kind is off or its plugin is not installed.</summary>
[RequiresRole(Role.Engineer)]
public sealed record GetPluginDataSourceQuery(DataSourceId Id) : IQuery<Result<PluginDataSourceDetails>>;

/// <summary>A plugin data source as edited in its dialog.</summary>
/// <param name="Version">Send it back with the update, so a concurrent edit is detected.</param>
/// <param name="Variables">The variables of the source, ordered by path.</param>
/// <param name="Settings">The kind's own settings, an instance of <see cref="DataSourceKind.SettingsType"/>.</param>
public sealed record PluginDataSourceDetails(
    DataSourceId Id,
    long Version,
    string Name,
    string PluginType,
    object Settings,
    IReadOnlyList<DataSourceVariableDetails> Variables
);
