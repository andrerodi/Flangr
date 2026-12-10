using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DataTargets;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Routes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AndRod.Flangr.Application.Routes.Running;

/// <summary>
/// Runs every data source that is in a <see cref="Route"/>: reads it once and publishes the values to the data
/// targets of all its routes.
/// </summary>
/// <remarks>
/// Reloads the routes every <see cref="RouteRunnerOptions.ReloadInterval"/>: new sources are started, unused ones
/// stopped, and a source whose own settings changed is reconnected. A change to the targets of a source starts, stops
/// or reconnects only the publishers concerned; the source stays connected.
/// A plugin source is read only while its kind is on (<see cref="SourceDefinition.KindState"/>, e.g. its license
/// allows it): it stops when its kind turns off and starts again by itself when it turns back on, without an edit.
/// </remarks>
public sealed class RouteRunner(
    IServiceScopeFactory scopeFactory,
    DataSourceConnectorProvider connectorProvider,
    DataTargetPublisherProvider publisherProvider,
    RouteMetrics metrics,
    IOptions<RouteRunnerOptions> options,
    ILogger<RouteRunner> logger
) : BackgroundService
{
    private readonly RouteRunnerOptions _options = options.Value;
    private readonly Dictionary<DataSourceId, SourceRun> _runs = [];

    /// <summary>The data sources running now, for tests.</summary>
    internal IReadOnlyCollection<SourceDefinition> Running => [.. _runs.Values.Select(r => r.Definition)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(_options.ReloadInterval);

        try
        {
            do
            {
                try
                {
                    IReadOnlyList<SourceDefinition> definitions = await LoadAsync(stoppingToken);
                    await ApplyAsync(definitions);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // E.g. the database is unavailable: keep the routes running as they are and try again.
                    logger.LogError(ex, "Could not reload the routes.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
        finally
        {
            await ApplyAsync([]);
        }
    }

    /// <summary>Loads every data source that is in a route, with the targets of its routes. Routes whose references vanished meanwhile are skipped.</summary>
    private async Task<IReadOnlyList<SourceDefinition>> LoadAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        DataSourceKinds kinds = scope.ServiceProvider.GetRequiredService<DataSourceKinds>();

        List<Route> routes = await db.Routes.AsNoTracking().ToListAsync(cancellationToken);

        DataSourceId[] sourceIds = [.. routes.SelectMany(r => r.Sources).Select(s => s.SourceId).Distinct()];
        DataTargetId[] targetIds = [.. routes.SelectMany(r => r.Targets).Select(t => t.TargetId).Distinct()];

        Dictionary<DataSourceId, DataSource> sources = await db
            .DataSources.AsNoTracking()
            .Where(s => sourceIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);
        Dictionary<DataTargetId, DataTarget> targets = await db
            .DataTargets.AsNoTracking()
            .Where(t => targetIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return SourceDefinition.Group(routes, sources, targets, kinds.StateOf);
    }

    /// <summary>
    /// Makes exactly <paramref name="definitions"/> run: starts new sources, stops missing ones, restarts those
    /// whose settings or kind state changed, and updates the targets of the others.
    /// </summary>
    internal async Task ApplyAsync(IReadOnlyCollection<SourceDefinition> definitions)
    {
        Dictionary<DataSourceId, SourceDefinition> wanted = definitions.ToDictionary(d => d.Source.Id);
        List<Task> stopping = [];
        List<Task> updating = [];

        foreach ((DataSourceId id, SourceRun run) in _runs.ToList())
        {
            if (
                !wanted.TryGetValue(id, out SourceDefinition? definition)
                || definition.Source.Version != run.SourceVersion
                || definition.KindState != run.KindState
            )
            {
                _runs.Remove(id);
                stopping.Add(run.StopAsync());
                logger.LogInformation(
                    definition is null ? "Stopping data source {SourceName}."
                        : definition.Source.Version != run.SourceVersion
                            ? "Stopping data source {SourceName} to apply its new configuration."
                        : "Stopping data source {SourceName} because the state of its kind changed.",
                    run.Definition.Source.Name
                );
            }
            else
            {
                // Keeps the route names in the logs current.
                run.Definition = definition;
                updating.Add(run.UpdateTargetsAsync(definition.Targets));
            }
        }

        // Stopped first, so a restarted source never runs twice at the same time.
        await Task.WhenAll([.. stopping, .. updating]);

        foreach (SourceDefinition definition in wanted.Values)
        {
            if (!_runs.ContainsKey(definition.Source.Id))
            {
                logger.LogInformation(
                    "Starting data source {SourceName} (routes {RouteNames}).",
                    definition.Source.Name,
                    string.Join(", ", definition.RouteNames)
                );
                _runs.Add(
                    definition.Source.Id,
                    SourceRun.Start(definition, connectorProvider, publisherProvider, metrics, _options, logger)
                );
            }
        }
    }
}
