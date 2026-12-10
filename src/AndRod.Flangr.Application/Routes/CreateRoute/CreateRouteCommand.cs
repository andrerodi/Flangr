using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.Routes.CreateRoute;

/// <summary>Creates a <see cref="Route"/> that sends the values of one or more data sources to one or more data targets.</summary>
/// <returns>The id of the new route.</returns>
[RequiresRole(Role.Engineer)]
public sealed record CreateRouteCommand(
    string Name,
    IReadOnlyCollection<DataSourceId> SourceIds,
    IReadOnlyCollection<DataTargetId> TargetIds
) : ICommand<Result<RouteId>>;

/// <summary>
/// Checks the request itself before the handler touches the database. Rules about the route
/// (name length etc.) are checked on the aggregate by the domain's validator.
/// </summary>
internal sealed class CreateRouteCommandValidator : AbstractValidator<CreateRouteCommand>
{
    public CreateRouteCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Route name must not be empty.");

        RuleFor(x => x.SourceIds).NotEmpty().WithMessage("Route must have at least one source.");

        RuleForEach(x => x.SourceIds).Must(id => id.IsInitialized()).WithMessage("Route source is required.");

        RuleFor(x => x.TargetIds).NotEmpty().WithMessage("Route must have at least one target.");

        RuleForEach(x => x.TargetIds).Must(id => id.IsInitialized()).WithMessage("Route target is required.");
    }
}
