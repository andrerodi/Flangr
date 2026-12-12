namespace AndRod.Flangr.Application.DataSources;

/// <summary>
/// A variable to add, see <see cref="AddOpcUaDataSourceVariables.AddOpcUaDataSourceVariablesCommand"/>.
/// </summary>
/// <param name="Path">
/// What to read: for OPC UA the node id, e.g. <c>ns=3;s="DB1"."Motor"</c>; for a plugin source the plugin's node
/// path.
/// </param>
/// <param name="Name">
/// A human readable name, e.g. the node's display name <c>Motor</c>; <c>null</c> to derive it from
/// <paramref name="Path"/>, see <see cref="Domain.DataSources.OpcUa.OpcUaDataSourceVariable.NameOf"/>.
/// </param>
public sealed record NewDataSourceVariable(string Path, string? Name = null);
