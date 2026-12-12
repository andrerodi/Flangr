using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Routes.DeleteRoute;

/// <summary>Deletes a route. Its data source and data targets stay.</summary>
[RequiresRole(Role.Engineer)]
public sealed record DeleteRouteCommand(RouteId Id) : ICommand<Result>;
