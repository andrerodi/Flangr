using AndRod.Flangr.Domain.Security;
using FluentValidation;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

internal sealed class GroupRoleMappingValidator : AbstractValidator<IReadOnlyList<GroupRoleMapping>>
{
    public GroupRoleMappingValidator()
    {
        RuleForEach(x => x)
            .Must(m => !string.IsNullOrWhiteSpace(m.Group))
            .WithMessage("A group mapping needs a group name.")
            .Must(m => m.Group is null || m.Group == m.Group.Trim())
            .WithMessage("Group must not start or end with spaces.")
            .Must(m => Enum.IsDefined(m.Role))
            .WithMessage("A group mapping needs a valid role.");

        RuleFor(x => x)
            .Must(x =>
                x.Where(m => !string.IsNullOrWhiteSpace(m.Group))
                    .GroupBy(m => m.Group.Trim(), StringComparer.OrdinalIgnoreCase)
                    .All(g => g.Count() == 1)
            )
            .WithMessage("Each group may be mapped only once.");
    }
}

internal sealed class ActiveDirectorySettingsValidator : AbstractValidator<ActiveDirectorySettings>
{
    public static readonly ActiveDirectorySettingsValidator Instance = new();

    public ActiveDirectorySettingsValidator()
    {
        RuleFor(x => x.Port).InclusiveBetween(1, 65535).WithMessage("Port must be between 1 and 65535.");
        RuleFor(x => x.Security).IsInEnum();
        RuleFor(x => x.Mappings).NotNull().SetValidator(new GroupRoleMappingValidator());

        When(
            x => x.Enabled,
            () =>
            {
                RuleFor(x => x.Host).NotEmpty().WithMessage("Host is required.");
                RuleFor(x => x.SearchBase).NotEmpty().WithMessage("Search base is required.");
                RuleFor(x => x.ServiceAccount).NotEmpty().WithMessage("Service account is required.");
                RuleFor(x => x.Mappings).NotEmpty().WithMessage("At least one group mapping is required.");
            }
        );
    }
}

internal sealed class OidcSettingsValidator : AbstractValidator<OidcSettings>
{
    public static readonly OidcSettingsValidator Instance = new();

    public OidcSettingsValidator()
    {
        RuleFor(x => x.Mappings).NotNull().SetValidator(new GroupRoleMappingValidator());

        // Also while off: the sign-in handler builds real options from a saved authority, so it can be tested first.
        RuleFor(x => x.Authority)
            .Must(a => Uri.TryCreate(a, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps)
            .WithMessage("Authority must be an absolute https URL.")
            .When(x => x.Enabled || !string.IsNullOrWhiteSpace(x.Authority));

        When(
            x => x.Enabled,
            () =>
            {
                RuleFor(x => x.ClientId).NotEmpty().WithMessage("Client id is required.");
                RuleFor(x => x.RoleClaim).NotEmpty().WithMessage("Role claim is required.");
                RuleFor(x => x.Mappings).NotEmpty().WithMessage("At least one group mapping is required.");
            }
        );
    }
}
