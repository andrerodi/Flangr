using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Users.CreateFirstAdmin;

/// <summary>
/// Creates the first administrator of a fresh install with the one-time setup code (see <see cref="ISetupCode"/>).
/// </summary>
/// <returns>
/// <see cref="ResultStatus.Forbidden"/> when no setup is pending or an administrator exists,
/// <see cref="ResultStatus.Unauthorized"/> for a wrong code, <see cref="ResultStatus.Invalid"/> with Identity's
/// complaints (e.g. a weak password); the code stays usable after a failure.
/// </returns>
[AnonymousAllowed]
public sealed record CreateFirstAdminCommand(string SetupCode, string UserName, string DisplayName, string Password)
    : ICommand<Result>
{
    // Neither the code nor the password must end up in logs.
    public override string ToString() =>
        $"{nameof(CreateFirstAdminCommand)} {{ UserName = {UserName}, DisplayName = {DisplayName} }}";
}

internal sealed class CreateFirstAdminCommandValidator : AbstractValidator<CreateFirstAdminCommand>
{
    public CreateFirstAdminCommandValidator()
    {
        RuleFor(x => x.SetupCode).NotEmpty().WithMessage("The setup code is required.");
        RuleFor(x => x.UserName).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("User name is required.");
        RuleFor(x => x.DisplayName).NotEmpty().WithMessage("Display name is required.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Password is required.");
    }
}

internal sealed class CreateFirstAdminCommandHandler(
    ISetupCode setupCode,
    IAppDbContext db,
    UserManager<LocalUser> users
) : ICommandHandler<CreateFirstAdminCommand, Result>
{
    // The check, the creation and the use of the code happen one request at a time.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async ValueTask<Result> Handle(CreateFirstAdminCommand command, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            return await CreateAsync(command, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<Result> CreateAsync(CreateFirstAdminCommand command, CancellationToken cancellationToken)
    {
        if (!setupCode.IsActive || await db.Users.AnyAsync(u => u.Role == Role.Admin && u.IsEnabled, cancellationToken))
        {
            return Result.Forbidden("The first administrator has already been created.");
        }

        if (!setupCode.Matches(command.SetupCode))
        {
            return Result.Unauthorized("The setup code is wrong.");
        }

        LocalUser user = new()
        {
            UserName = command.UserName.Trim(),
            DisplayName = command.DisplayName.Trim(),
            Role = Role.Admin,
            IsEnabled = true,
        };
        IdentityResult created = await users.CreateAsync(user, command.Password);
        if (!created.Succeeded)
        {
            return created.ToInvalid();
        }

        await db.SetupCodes.ExecuteDeleteAsync(cancellationToken);
        setupCode.Consume();
        return Result.Success();
    }
}
