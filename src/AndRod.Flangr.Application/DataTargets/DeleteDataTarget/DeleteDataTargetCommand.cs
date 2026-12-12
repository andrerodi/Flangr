using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataTargets.DeleteDataTarget;

/// <summary>Deletes a data target of any kind.</summary>
/// <returns><see cref="ResultStatus.Conflict"/> naming the routes that still send to it.</returns>
[RequiresRole(Role.Engineer)]
public sealed record DeleteDataTargetCommand(DataTargetId Id) : ICommand<Result>;
