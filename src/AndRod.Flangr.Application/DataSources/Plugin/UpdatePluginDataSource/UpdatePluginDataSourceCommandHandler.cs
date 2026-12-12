using AndRod.Flangr.Application.DataSources.OpcUa.CreateOpcUaDataSource;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.DataSources.Plugin.UpdatePluginDataSource;

internal sealed class UpdatePluginDataSourceCommandHandler(IAppDbContext db, DataSourceKinds kinds)
    : ICommandHandler<UpdatePluginDataSourceCommand, Result>
{
    public async ValueTask<Result> Handle(
        UpdatePluginDataSourceCommand command,
        CancellationToken cancellationToken
    )
    {
        PluginDataSource? source = await db
            .DataSources.OfType<PluginDataSource>()
            .SingleOrDefaultAsync(s => s.Id == command.Id, cancellationToken);

        if (source is null)
        {
            return Result.NotFound($"Data source '{command.Id}' does not exist.");
        }

        Result<IDataSourceKindService> resolved = PluginKindResolver.Resolve(
            kinds,
            source.PluginType,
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

        db.ExpectVersion(source, command.Version);
        Result renamed = source.Rename(name);

        if (!renamed.IsSuccess)
        {
            return Result.Invalid(renamed.ValidationErrors);
        }

        // Counts once per save, so a settings-only change still restarts a run of this source.
        source.Touch();

        Result saved = await db.SaveUniquelyNamedAsync(
            ct => NameTakenAsync(name, ct),
            CreateOpcUaDataSourceCommandHandler.NameConflictMessage(name),
            cancellationToken
        );

        if (!saved.IsSuccess)
        {
            return Result.Conflict([.. saved.Errors]);
        }

        // In the same transaction: a failed settings save rolls the rename back too.
        return await resolved.Value.SaveSettingsAsync(source.Id, command.Settings, cancellationToken);

        Task<bool> NameTakenAsync(string candidate, CancellationToken ct) =>
            db.DataSources.AnyAsync(s => s.Name == candidate && s.Id != command.Id, ct);
    }
}
