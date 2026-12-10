using Ardalis.Result;

namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>Finds the service of a kind for a command, or says why it cannot be used.</summary>
internal static class PluginKindResolver
{
    /// <summary>
    /// The service of <paramref name="pluginType"/> if its kind is installed and on and <paramref name="settings"/>
    /// is the kind's settings type; otherwise an Invalid result with the reason.
    /// </summary>
    public static Result<IDataSourceKindService> Resolve(DataSourceKinds kinds, string pluginType, object? settings)
    {
        DataSourceKindState state = kinds.StateOf(pluginType);

        if (!state.IsOn)
        {
            return Result.Invalid(new ValidationError(state.Reason!));
        }

        IDataSourceKindService? service = kinds.Service(pluginType);
        DataSourceKind? kind = kinds.All.FirstOrDefault(k => k.PluginType == pluginType);

        if (service is null || kind is null)
        {
            return Result.Invalid(new ValidationError(DataSourceKinds.NotInstalled.Reason!));
        }

        if (settings is null || !kind.SettingsType.IsInstanceOfType(settings))
        {
            return Result.Invalid(new ValidationError($"Settings must be of type {kind.SettingsType.Name}."));
        }

        return Result.Success(service);
    }
}
