using AndRod.Flangr.Application.DataSources.OpcUa.GetOpcUaDataSource;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.DataSources.Plugin.GetPluginDataSource;

internal sealed class GetPluginDataSourceQueryHandler(
    IAppDbContext db,
    DataSourceKinds kinds,
    ILogger<GetPluginDataSourceQueryHandler> logger
)
    : IQueryHandler<GetPluginDataSourceQuery, Result<PluginDataSourceDetails>>
{
    public async ValueTask<Result<PluginDataSourceDetails>> Handle(
        GetPluginDataSourceQuery query,
        CancellationToken cancellationToken
    )
    {
        PluginDataSource? source = await db
            .DataSources.AsNoTracking()
            .OfType<PluginDataSource>()
            .SingleOrDefaultAsync(s => s.Id == query.Id, cancellationToken);

        if (source is null)
        {
            return Result.NotFound($"Data source '{query.Id}' does not exist.");
        }

        DataSourceKindState state = kinds.StateOf(source);

        if (!state.IsOn)
        {
            return Result.Invalid(new ValidationError(state.Reason!));
        }

        if (kinds.Service(source.PluginType) is not { } service)
        {
            return Result.Invalid(new ValidationError(DataSourceKinds.NotInstalled.Reason!));
        }

        object settings;

        try
        {
            settings = await service.LoadSettingsAsync(source.Id, cancellationToken) ?? service.NewSettings();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "The settings of data source {DataSourceId} of kind {PluginType} could not be loaded.",
                source.Id,
                source.PluginType
            );
            return Result.Error("The plugin could not load the settings.");
        }

        return new PluginDataSourceDetails(
            source.Id,
            source.Version,
            source.Name,
            source.PluginType,
            settings,
            [
                .. source
                    .VariableEndpoints.Select(v => new DataSourceVariableDetails(v.Id, v.Path, v.Name))
                    .OrderBy(v => v.Path, StringComparer.Ordinal),
            ]
        );
    }
}
