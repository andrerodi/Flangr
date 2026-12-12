using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DataSources.Plugin.GetPluginDataSource;
using Ardalis.Result;

namespace AndRod.Flangr.Web.Components.Setup;

/// <summary>Which kind of data source the variables dialog edits.</summary>
public enum VariablesSourceKind
{
    Plugin,
    OpcUa,

    /// <summary>The plugin query failed for another reason than "not a plugin source"; its error is shown as is.</summary>
    Failed,
}

public static class VariablesSourceKinds
{
    /// <summary>Only a NotFound means the source is no plugin source, and so an OPC UA one.</summary>
    public static VariablesSourceKind Of(Result<PluginDataSourceDetails> plugin) =>
        plugin.IsSuccess ? VariablesSourceKind.Plugin
        : plugin.Status == ResultStatus.NotFound ? VariablesSourceKind.OpcUa
        : VariablesSourceKind.Failed;
}

/// <summary>How the variables dialog speaks of the path of a variable, which differs by kind.</summary>
/// <param name="Label">The label of the field to add a variable by hand.</param>
/// <param name="Placeholder">An example path shown in the empty field; <c>null</c> for none.</param>
/// <param name="Noun">What a path is called in running text.</param>
public sealed record VariablePathTexts(string Label, string? Placeholder, string Noun)
{
    /// <summary>The texts of an OPC UA source, whose paths are node ids.</summary>
    public static VariablePathTexts OpcUa { get; } = new("Add by node id", "ns=2;s=Machine1.Temperature", "node id");

    /// <summary>The texts the plugin's kind gives, or its defaults.</summary>
    public static VariablePathTexts Of(IDataSourceKindService kind) =>
        new(kind.PathLabel, kind.PathPlaceholder, kind.PathNoun);
}
