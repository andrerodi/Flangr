using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.RemoveDataSourceVariable;

/// <summary>Removes a variable from a data source (OPC UA).</summary>
[RequiresRole(Role.Engineer)]
public sealed record RemoveDataSourceVariableCommand(DataSourceId Id, DataSourceVariableId VariableId)
    : ICommand<Result>;
