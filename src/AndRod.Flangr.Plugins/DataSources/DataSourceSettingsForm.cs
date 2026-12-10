using Microsoft.AspNetCore.Components;

namespace AndRod.Flangr.Plugins.DataSources;

/// <summary>
/// The base of a data source kind's settings form: the protocol fields, shown in the core's edit dialog below the
/// name. It edits <see cref="Settings"/> in place; the core saves them with the kind's service.
/// </summary>
/// <typeparam name="TSettings">The kind's settings model.</typeparam>
public abstract class DataSourceSettingsForm<TSettings> : ComponentBase
{
    /// <summary>The settings to edit: new ones from <c>NewSettings</c>, or the stored ones.</summary>
    [Parameter, EditorRequired]
    public TSettings Settings { get; set; } = default!;

    /// <summary>
    /// Whether the source is being edited rather than created, e.g. to explain a password left empty.
    /// </summary>
    [Parameter]
    public bool HasStoredSettings { get; set; }
}
