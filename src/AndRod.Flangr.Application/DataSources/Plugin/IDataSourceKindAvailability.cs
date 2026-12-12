namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>
/// Whether a registered kind can be used at all, e.g. its plugin failed to start. Unavailable kinds are not listed
/// and count as off with the reason "Plugin not installed". The default says yes to every kind.
/// </summary>
public interface IDataSourceKindAvailability
{
    bool IsAvailable(DataSourceKind kind);
}

internal sealed class AlwaysAvailable : IDataSourceKindAvailability
{
    public bool IsAvailable(DataSourceKind kind) => true;
}
