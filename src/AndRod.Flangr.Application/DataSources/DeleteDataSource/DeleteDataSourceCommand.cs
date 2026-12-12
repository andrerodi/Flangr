using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.DeleteDataSource;

/// <summary>Deletes a data source with its variables.</summary>
/// <returns><see cref="ResultStatus.Conflict"/> naming the routes that still read from it.</returns>
[RequiresRole(Role.Engineer)]
public sealed record DeleteDataSourceCommand(DataSourceId Id) : ICommand<Result>;
