using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.DataSources.RemoveDataSourceVariable;

internal sealed class RemoveDataSourceVariableCommandHandler(IAppDbContext db)
    : ICommandHandler<RemoveDataSourceVariableCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveDataSourceVariableCommand command, CancellationToken cancellationToken)
    {
        DataSource? source = await db.DataSources.SingleOrDefaultAsync(s => s.Id == command.Id, cancellationToken);
        DataSourceVariable? variable = source?.VariableEndpoints.FirstOrDefault(v => v.Id == command.VariableId);

        // Each source type removes only its own variable type.
        bool removed = (source, variable) switch
        {
            (OpcUaDataSource opcUa, OpcUaDataSourceVariable opcUaVariable) => opcUa.RemoveVariableEndpoint(
                opcUaVariable
            ),
            (PluginDataSource plugin, PluginDataSourceVariable pluginVariable) => plugin.RemoveVariableEndpoint(
                pluginVariable
            ),
            _ => false,
        };

        if (!removed)
        {
            return Result.NotFound($"Variable '{command.VariableId}' of data source '{command.Id}' does not exist.");
        }

        return await db.SaveAsync(cancellationToken);
    }
}
