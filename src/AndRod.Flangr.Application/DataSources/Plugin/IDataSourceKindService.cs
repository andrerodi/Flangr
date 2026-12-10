using AndRod.Flangr.Domain.DataSources;
using Ardalis.Result;

namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>
/// What the core asks of a plugin's data source kind. Implemented by the plugin and registered scoped with
/// <c>AddDataSourceKind</c>; the core reaches it through <see cref="DataSourceKinds"/>.
/// </summary>
/// <remarks>
/// The settings are the kind's own model (<see cref="DataSourceKind.SettingsType"/>), passed as <see cref="object"/>.
/// They live in a table of the plugin whose foreign key to <c>DataSources</c> deletes them with the source, so
/// there is no delete method. Settings are read and written through <see cref="Persistence.ISharedTransaction"/>,
/// so they join the command's transaction.
/// </remarks>
public interface IDataSourceKindService
{
    /// <summary>The key of the kind, as registered.</summary>
    string PluginType { get; }

    /// <summary>The name of the kind, as registered.</summary>
    string DisplayName { get; }

    /// <summary>Whether the kind works now, e.g. by its license. Cheap: cached by the plugin.</summary>
    DataSourceKindState State { get; }

    /// <summary>
    /// Whether the kind would work with the given license text, for the license upload guard.
    /// </summary>
    bool IsOnWith(string licenseText, Guid installationId);

    /// <summary>New settings with their defaults, for the add dialog.</summary>
    object NewSettings();

    /// <summary>The stored settings of a source, or <c>null</c> if there are none.</summary>
    Task<object?> LoadSettingsAsync(DataSourceId id, CancellationToken ct);

    /// <summary>Validates and stores the settings of a source, adding or replacing them.</summary>
    /// <returns>
    /// <see cref="Result.Success()"/>; <see cref="Result.SuccessWithMessage"/> with a warning to show, e.g. that the
    /// device could not be asked; or <see cref="ResultStatus.Invalid"/>.
    /// </returns>
    Task<Result> SaveSettingsAsync(DataSourceId id, object settings, CancellationToken ct);

    /// <summary>
    /// Checks the variables of a source after the user added some, e.g. that the device can still read them all
    /// in time. Called inside the add command's transaction, after the new variables were added and before they
    /// are saved; the stored settings can be loaded as in <see cref="LoadSettingsAsync"/>.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <param name="variables">
    /// Every variable the source will have: the ones it had and the new ones. Paths are the plugin's node paths.
    /// </param>
    /// <returns>
    /// <see cref="Result.Success()"/>; <see cref="Result.SuccessWithMessage"/> with a warning to show, e.g. that the
    /// device could not be asked; or <see cref="ResultStatus.Invalid"/> to refuse the add, which then saves nothing.
    /// </returns>
    Task<Result> CheckVariablesAsync(
        DataSourceId id,
        IReadOnlyList<DataSourceVariable> variables,
        CancellationToken ct
    );

    /// <summary>Where the settings connect to, shown in the overview, e.g. <c>plc://10.0.0.5</c>.</summary>
    string Endpoint(object settings);

    /// <summary>
    /// A new, not yet connected connector for settings that may not be saved yet, e.g. to browse before saving.
    /// </summary>
    Result<IDataSourceConnector> CreateConnector(object settings, IReadOnlyList<DataSourceVariable> variables);

    /// <summary>The name a new variable gets when the user picks <paramref name="node"/>.</summary>
    string DefaultVariableName(DataSourceNode node);

    /// <summary>The label of the field to add a variable by its path, e.g. <c>Add by symbol path</c>.</summary>
    string PathLabel => "Add by path";

    /// <summary>An example path shown in the empty field; <c>null</c> for none.</summary>
    string? PathPlaceholder => null;

    /// <summary>What a path is called in running text, e.g. <c>symbol path</c>.</summary>
    string PathNoun => "path";
}
