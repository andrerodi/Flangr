using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users.CreateLocalUser;

/// <summary>Creates an enabled local account. Invalid for a taken user name or a weak password.</summary>
[RequiresRole(Role.Admin)]
public sealed record CreateLocalUserCommand(string UserName, string DisplayName, Role Role, string Password)
    : ICommand<Result<Guid>>
{
    // The password must not end up in logs.
    public override string ToString() =>
        $"{nameof(CreateLocalUserCommand)} {{ UserName = {UserName}, DisplayName = {DisplayName}, Role = {Role} }}";
}

internal sealed class CreateLocalUserCommandValidator : AbstractValidator<CreateLocalUserCommand>
{
    public CreateLocalUserCommandValidator()
    {
        RuleFor(x => x.UserName).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("User name is required.");
        RuleFor(x => x.DisplayName).NotEmpty().WithMessage("Display name is required.");
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.Password).NotEmpty().WithMessage("Password is required.");
    }
}

internal sealed class CreateLocalUserCommandHandler(UserManager<LocalUser> users)
    : ICommandHandler<CreateLocalUserCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateLocalUserCommand command, CancellationToken cancellationToken)
    {
        LocalUser user = new()
        {
            UserName = command.UserName.Trim(),
            DisplayName = command.DisplayName.Trim(),
            Role = command.Role,
            IsEnabled = true,
        };
        IdentityResult created = await users.CreateAsync(user, command.Password);
        return created.Succeeded ? Result.Success(user.Id) : created.ToInvalid();
    }
}
