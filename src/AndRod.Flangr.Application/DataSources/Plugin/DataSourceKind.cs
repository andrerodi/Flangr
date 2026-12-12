namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>
/// A kind of data source that a plugin adds, e.g. a PLC protocol. Registered with <c>AddDataSourceKind</c>.
/// </summary>
/// <param name="PluginType">
/// The stable key stored in each source of this kind (<c>PluginDataSource.PluginType</c>); never change it.
/// </param>
/// <param name="DisplayName">The name shown to users, e.g. in the add menu.</param>
/// <param name="Icon">An SVG icon such as <c>Icons.Material.Filled.Memory</c> of MudBlazor.</param>
/// <param name="FormType">The component with the kind's settings fields, a <c>DataSourceSettingsForm</c>.</param>
/// <param name="SettingsType">The settings model the form edits.</param>
public sealed record DataSourceKind(
    string PluginType,
    string DisplayName,
    string Icon,
    Type FormType,
    Type SettingsType
);
