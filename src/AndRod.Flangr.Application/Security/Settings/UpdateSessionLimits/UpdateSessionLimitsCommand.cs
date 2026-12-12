using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Security.Settings.UpdateSessionLimits;

/// <summary>Sets how long a sign-in lasts; a null limit switches that limit off.</summary>
[RequiresRole(Role.Admin)]
public sealed record UpdateSessionLimitsCommand(TimeSpan? IdleTimeout, TimeSpan? MaxSessionLength) : ICommand<Result>;

internal sealed class UpdateSessionLimitsCommandHandler(IAppDbContext db)
    : ICommandHandler<UpdateSessionLimitsCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateSessionLimitsCommand command, CancellationToken cancellationToken)
    {
        SignInSettings settings = await db.LoadForUpdateAsync(cancellationToken);
        Result applied = settings.UpdateSessionLimits(new SessionLimits(command.IdleTimeout, command.MaxSessionLength));
        return await db.SaveIfAsync(applied, cancellationToken);
    }
}
