using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Routes.GetRoute;

/// <summary>Gets a route to edit it.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetRouteQuery(RouteId Id) : IQuery<Result<RouteDetails>>;

/// <summary>A route as edited in its dialog.</summary>
/// <param name="Version">Send it back with the update, so a concurrent edit is detected.</param>
public sealed record RouteDetails(
    RouteId Id,
    long Version,
    string Name,
    IReadOnlyList<DataSourceId> SourceIds,
    IReadOnlyList<DataTargetId> TargetIds
);
