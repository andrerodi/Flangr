using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users.DeleteLocalUser;

/// <summary>Deletes a local account. The last enabled administrator cannot be deleted.</summary>
[RequiresRole(Role.Admin)]
public sealed record DeleteLocalUserCommand(Guid Id) : ICommand<Result>;

internal sealed class DeleteLocalUserCommandHandler(UserManager<LocalUser> users, IAppDbContext db)
    : ICommandHandler<DeleteLocalUserCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteLocalUserCommand command, CancellationToken cancellationToken)
    {
        LocalUser? user = await users.FindByIdAsync(command.Id.ToString());
        if (user is null)
        {
            return Result.NotFound();
        }

        if (await LocalAdmins.IsLastEnabledAdminAsync(db, user.Id, cancellationToken))
        {
            return Result.Invalid(new ValidationError(LocalAdmins.LastAdminMessage));
        }

        IdentityResult deleted = await users.DeleteAsync(user);
        return deleted.Succeeded ? Result.Success() : deleted.ToInvalid();
    }
}
