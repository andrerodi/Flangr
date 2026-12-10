using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users.ResetLocalUserPassword;

/// <summary>Sets a new password, renews the security stamp (signing the user out) and clears any lockout.</summary>
[RequiresRole(Role.Admin)]
public sealed record ResetLocalUserPasswordCommand(Guid Id, string NewPassword) : ICommand<Result>
{
    // The password must not end up in logs.
    public override string ToString() => $"{nameof(ResetLocalUserPasswordCommand)} {{ Id = {Id} }}";
}

internal sealed class ResetLocalUserPasswordCommandValidator : AbstractValidator<ResetLocalUserPasswordCommand>
{
    public ResetLocalUserPasswordCommandValidator()
    {
        RuleFor(x => x.NewPassword).NotEmpty().WithMessage("Password is required.");
    }
}

internal sealed class ResetLocalUserPasswordCommandHandler(UserManager<LocalUser> users)
    : ICommandHandler<ResetLocalUserPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ResetLocalUserPasswordCommand command, CancellationToken cancellationToken)
    {
        LocalUser? user = await users.FindByIdAsync(command.Id.ToString());
        if (user is null)
        {
            return Result.NotFound();
        }

        // Validate first, so a rejected password leaves the old one in place.
        foreach (IPasswordValidator<LocalUser> validator in users.PasswordValidators)
        {
            IdentityResult valid = await validator.ValidateAsync(users, user, command.NewPassword);
            if (!valid.Succeeded)
            {
                return valid.ToInvalid();
            }
        }

        IdentityResult removed = await users.RemovePasswordAsync(user);
        IdentityResult reset = removed.Succeeded ? await users.AddPasswordAsync(user, command.NewPassword) : removed;
        if (!reset.Succeeded)
        {
            return reset.ToInvalid();
        }

        IdentityResult stamped = await users.UpdateSecurityStampAsync(user);
        if (!stamped.Succeeded)
        {
            return stamped.ToInvalid();
        }

        IdentityResult unlocked = await users.SetLockoutEndDateAsync(user, null);
        if (!unlocked.Succeeded)
        {
            return unlocked.ToInvalid();
        }

        IdentityResult cleared = await users.ResetAccessFailedCountAsync(user);
        if (!cleared.Succeeded)
        {
            return cleared.ToInvalid();
        }

        return Result.Success();
    }
}
