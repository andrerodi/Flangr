using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.Routes.UpdateRoute;

/// <summary>Changes the name, data sources and data targets of a route.</summary>
/// <param name="Version">The version the edit is based on, see <c>RouteDetails.Version</c>.</param>
/// <param name="SourceIds">All sources the route reads from afterwards.</param>
/// <param name="TargetIds">All targets the route sends to afterwards.</param>
[RequiresRole(Role.Engineer)]
public sealed record UpdateRouteCommand(
    RouteId Id,
    long Version,
    string Name,
    IReadOnlyCollection<DataSourceId> SourceIds,
    IReadOnlyCollection<DataTargetId> TargetIds
) : ICommand<Result>;

internal sealed class UpdateRouteCommandValidator : AbstractValidator<UpdateRouteCommand>
{
    public UpdateRouteCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Route name must not be empty.");

        RuleFor(x => x.SourceIds).NotEmpty().WithMessage("Route must have at least one source.");

        RuleForEach(x => x.SourceIds).Must(id => id.IsInitialized()).WithMessage("Route source is required.");

        RuleFor(x => x.TargetIds).NotEmpty().WithMessage("Route must have at least one target.");

        RuleForEach(x => x.TargetIds).Must(id => id.IsInitialized()).WithMessage("Route target is required.");
    }
}
