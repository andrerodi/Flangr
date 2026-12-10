using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Health.CheckPartnerHealth;

/// <summary>Checks every data source and data target now instead of waiting for the next round.</summary>
[RequiresRole(Role.Viewer)]
public sealed record CheckPartnerHealthCommand : ICommand<Result>;

internal sealed class CheckPartnerHealthCommandHandler(PartnerHealthChecker checker)
    : ICommandHandler<CheckPartnerHealthCommand, Result>
{
    public async ValueTask<Result> Handle(CheckPartnerHealthCommand command, CancellationToken cancellationToken)
    {
        await checker.CheckAllAsync(cancellationToken);
        return Result.Success();
    }
}
