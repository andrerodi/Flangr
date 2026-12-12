using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Routes;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Routes.DeleteRoute;

internal sealed class DeleteRouteCommandHandler(IAppDbContext db) : ICommandHandler<DeleteRouteCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteRouteCommand command, CancellationToken cancellationToken)
    {
        Route? route = await db.Routes.SingleOrDefaultAsync(r => r.Id == command.Id, cancellationToken);

        if (route is null)
        {
            return Result.NotFound($"Route '{command.Id}' does not exist.");
        }

        db.Routes.Remove(route);

        return await db.SaveAsync(cancellationToken);
    }
}
