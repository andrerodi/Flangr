using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.DataSources.Plugin.AddPluginDataSourceVariables;

internal sealed class AddPluginDataSourceVariablesCommandHandler(
    IAppDbContext db,
    DataSourceKinds kinds,
    IValidator<PluginDataSourceVariable> validator
) : ICommandHandler<AddPluginDataSourceVariablesCommand, Result>
{
    public async ValueTask<Result> Handle(
        AddPluginDataSourceVariablesCommand command,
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

        // Without its plugin, or while it is off, there is no one to ask; the add is refused.
        DataSourceKindState state = kinds.StateOf(source);

        if (!state.IsOn || kinds.Service(source.PluginType) is not { } service)
        {
            return Result.Invalid(new ValidationError(state.Reason ?? DataSourceKinds.NotInstalled.Reason!));
        }

        List<PluginDataSourceVariable> variables = [];
        List<ValidationError> errors = [];

        foreach (NewDataSourceVariable variable in command.Variables)
        {
            string path = variable.Path.Trim();
            string name = variable.Name?.Trim() is { Length: > 0 } trimmed ? trimmed : path;
            PluginDataSourceVariable created = PluginDataSourceVariable.Create(path, name);
            FluentValidation.Results.ValidationResult validation = await validator.ValidateAsync(
                created,
                cancellationToken
            );

            if (validation.IsValid)
            {
                variables.Add(created);
            }
            else
            {
                errors.AddRange(validation.AsErrors());
            }
        }

        if (errors.Count > 0)
        {
            return Result.Invalid(errors);
        }

        int added = variables.Count(source.AddVariableEndpoint);

        if (added == 0)
        {
            return Result.Success();
        }

        Result checkedByKind = await service.CheckVariablesAsync(
            source.Id,
            [.. source.PluginVariableEndpoints.Cast<DataSourceVariable>()],
            cancellationToken
        );

        if (!checkedByKind.IsSuccess)
        {
            // Not saved, and the failed result rolls the command's transaction back.
            return checkedByKind;
        }

        Result saved = await db.SaveAsync(cancellationToken);

        return saved.IsSuccess ? checkedByKind : saved;
    }
}
