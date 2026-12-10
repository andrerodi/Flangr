namespace AndRod.Flangr.Plugins.DataSources;

/// <summary>
/// The core's <c>DataSources</c> table as a plugin's model sees it: only the key, so a settings table can reference
/// it. Mapped by <see cref="PluginContext.MapCoreDataSources"/>; never written by the plugin.
/// </summary>
public sealed class CoreDataSource
{
    public Guid Id { get; private set; }
}
