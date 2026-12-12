using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users.UpdateLocalUser;

/// <summary>
/// Changes the display name, role and enabled flag. A changed role or flag renews the security stamp, which signs
/// the user's sessions out. The last enabled administrator can be neither demoted nor disabled.
/// </summary>
[RequiresRole(Role.Admin)]
public sealed record UpdateLocalUserCommand(Guid Id, string DisplayName, Role Role, bool IsEnabled)
    : ICommand<Result>;

internal sealed class UpdateLocalUserCommandValidator : AbstractValidator<UpdateLocalUserCommand>
{
    public UpdateLocalUserCommandValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().WithMessage("Display name is required.");
        RuleFor(x => x.Role).IsInEnum();
    }
}

internal sealed class UpdateLocalUserCommandHandler(UserManager<LocalUser> users, IAppDbContext db)
    : ICommandHandler<UpdateLocalUserCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateLocalUserCommand command, CancellationToken cancellationToken)
    {
        LocalUser? user = await users.FindByIdAsync(command.Id.ToString());
        if (user is null)
        {
            return Result.NotFound();
        }

        bool accessChanged = user.Role != command.Role || user.IsEnabled != command.IsEnabled;
        bool losesAdmin = command.Role != Role.Admin || !command.IsEnabled;
        if (
            accessChanged
            && losesAdmin
            && await LocalAdmins.IsLastEnabledAdminAsync(db, user.Id, cancellationToken)
        )
        {
            return Result.Invalid(new ValidationError(LocalAdmins.LastAdminMessage));
        }

        user.DisplayName = command.DisplayName.Trim();
        user.Role = command.Role;
        user.IsEnabled = command.IsEnabled;
        IdentityResult updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return updated.ToInvalid();
        }

        if (accessChanged)
        {
            IdentityResult stamped = await users.UpdateSecurityStampAsync(user);
            if (!stamped.Succeeded)
            {
                return stamped.ToInvalid();
            }
        }

        return Result.Success();
    }
}
