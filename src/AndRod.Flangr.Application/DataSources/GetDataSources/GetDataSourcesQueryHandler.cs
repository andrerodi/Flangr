using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Domain.Routes;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.DataSources.GetDataSources;

internal sealed class GetDataSourcesQueryHandler(
    IAppDbContext db,
    DataSourceKinds kinds,
    ILogger<GetDataSourcesQueryHandler> logger
) : IQueryHandler<GetDataSourcesQuery, IReadOnlyList<DataSourceSummary>>
{
    public async ValueTask<IReadOnlyList<DataSourceSummary>> Handle(
        GetDataSourcesQuery query,
        CancellationToken cancellationToken
    )
    {
        // Few rows: loaded whole and mapped in memory, so the per-protocol configuration needs no SQL casts.
        List<DataSource> sources = await db.DataSources.AsNoTracking().ToListAsync(cancellationToken);
        // Mapped in memory too: SelectMany over the auto-included sources needs APPLY, which SQLite lacks.
        List<Route> routes = await db.Routes.AsNoTracking().ToListAsync(cancellationToken);
        ILookup<DataSourceId, string> routeNames = routes
            .SelectMany(r => r.Sources.Select(s => (s.SourceId, RouteName: r.Name)))
            .ToLookup(r => r.SourceId, r => r.RouteName);

        // A plugin's settings are in its own tables, so only it knows the endpoint; not for a source it does not read.
        Dictionary<DataSourceId, string> endpoints = [];
        foreach (PluginDataSource plugin in sources.OfType<PluginDataSource>().Where(p => kinds.StateOf(p).IsOn))
        {
            if (await PluginEndpointAsync(plugin, cancellationToken) is { } endpoint)
            {
                endpoints[plugin.Id] = endpoint;
            }
        }

        return
        [
            .. sources
                .Select(source => new DataSourceSummary(
                    source.Id,
                    source.Name,
                    Kind(source),
                    source is OpcUaDataSource opcUa
                        ? opcUa.Configuration.EndpointUrl.ToString()
                        : endpoints.GetValueOrDefault(source.Id, ""),
                    source.VariableEndpoints.Count,
                    [.. routeNames[source.Id].Order(StringComparer.OrdinalIgnoreCase)],
                    kinds.StateOf(source) is { IsOn: false } state ? state.Reason : null,
                    (source as PluginDataSource)?.PluginType
                ))
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }

    private string Kind(DataSource source) =>
        source switch
        {
            OpcUaDataSource => CoreDataSourceKinds.OPC_UA,
            PluginDataSource plugin => kinds.All.FirstOrDefault(k => k.PluginType == plugin.PluginType)?.DisplayName
                ?? $"Unknown plugin ({plugin.PluginType})",
            _ => source.GetType().Name,
        };

    /// <summary>
    /// The endpoint of a plugin source, from its settings; <c>null</c> if it has none, or if the plugin throws
    /// (logged), so one broken plugin never hides the other sources.
    /// </summary>
    private async Task<string?> PluginEndpointAsync(PluginDataSource source, CancellationToken cancellationToken)
    {
        try
        {
            return kinds.Service(source.PluginType) is { } service
                && await service.LoadSettingsAsync(source.Id, cancellationToken) is { } settings
                ? service.Endpoint(settings)
                : null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "The endpoint of data source {DataSourceId} of kind {PluginType} could not be read.",
                source.Id,
                source.PluginType
            );
            return null;
        }
    }
}
