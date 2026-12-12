using AndRod.Flangr.Application.DataSources.Plugin;

namespace AndRod.Flangr.Web.Plugins;

/// <summary>A kind is available while the plugin that registered it runs, see <see cref="PluginCatalog.IsShown(DataSourceKind)"/>.</summary>
internal sealed class PluginKindAvailability(PluginCatalog plugins) : IDataSourceKindAvailability
{
    public bool IsAvailable(DataSourceKind kind) => plugins.IsShown(kind);
}
