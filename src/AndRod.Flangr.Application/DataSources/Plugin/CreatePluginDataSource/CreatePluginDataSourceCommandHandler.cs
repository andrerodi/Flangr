using AndRod.Flangr.Application.DataSources.OpcUa.CreateOpcUaDataSource;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.DataSources.Plugin.CreatePluginDataSource;

internal sealed class CreatePluginDataSourceCommandHandler(IAppDbContext db, DataSourceKinds kinds)
    : ICommandHandler<CreatePluginDataSourceCommand, Result<DataSourceId>>
{
    public async ValueTask<Result<DataSourceId>> Handle(
        CreatePluginDataSourceCommand command,
        CancellationToken cancellationToken
    )
    {
        Result<IDataSourceKindService> resolved = PluginKindResolver.Resolve(
            kinds,
            command.PluginType,
            command.Settings
        );

        if (!resolved.IsSuccess)
        {
            return Result.Invalid(resolved.ValidationErrors);
        }

        string name = command.Name.Trim();

        if (await NameTakenAsync(name, cancellationToken))
        {
            return Result.Conflict(CreateOpcUaDataSourceCommandHandler.NameConflictMessage(name));
        }

        Result<PluginDataSource> created = PluginDataSource.Create(name, command.PluginType);

        if (!created.IsSuccess)
        {
            return Result.Invalid(created.ValidationErrors);
        }

        PluginDataSource source = created.Value;
        db.DataSources.Add(source);
        Result saved = await db.SaveUniquelyNamedAsync(
            ct => NameTakenAsync(name, ct),
            CreateOpcUaDataSourceCommandHandler.NameConflictMessage(name),
            cancellationToken
        );

        if (!saved.IsSuccess)
        {
            return Result.Conflict([.. saved.Errors]);
        }

        // The core row is in the transaction now, so the plugin's table can point at it. A failure here rolls back both.
        Result settings = await resolved.Value.SaveSettingsAsync(source.Id, command.Settings, cancellationToken);

        // A warning of the plugin travels on as the success message; a failure keeps its status and messages.
        return settings.IsSuccess ? Result<DataSourceId>.Success(source.Id, settings.SuccessMessage) : Failed(settings);
    }

    /// <summary>The failed settings save as the command's result, so the user sees the plugin's messages.</summary>
    private static Result<DataSourceId> Failed(Result settings) =>
        settings.Status switch
        {
            ResultStatus.Invalid => Result.Invalid(settings.ValidationErrors),
            ResultStatus.Error => Result.Error(new ErrorList(settings.Errors, settings.CorrelationId)),
            ResultStatus.Conflict => Result.Conflict([.. settings.Errors]),
            _ => Result.Error("Saving the settings failed."),
        };

    private Task<bool> NameTakenAsync(string name, CancellationToken cancellationToken) =>
        db.DataSources.AnyAsync(s => s.Name == name, cancellationToken);
}
