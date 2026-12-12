using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Mediator;

namespace AndRod.Flangr.Application.Routes.GetRoutes;

/// <summary>Lists all routes for the node board, ordered by name.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetRoutesQuery : IQuery<IReadOnlyList<RouteSummary>>;

/// <summary>A route as listed on the node board.</summary>
public sealed record RouteSummary(
    RouteId Id,
    string Name,
    IReadOnlyList<RouteSourceSummary> Sources,
    IReadOnlyList<RouteTargetSummary> Targets
);

/// <summary>A data target a route sends to.</summary>
public sealed record RouteTargetSummary(DataTargetId Id, string Name);

/// <summary>A data source a route reads from.</summary>
public sealed record RouteSourceSummary(DataSourceId Id, string Name);
