using AndRod.Flangr.Base.Domain.Entities;
using AndRod.Flangr.Base.Domain.Identifiers;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation.Results;
using Vogen;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>Identity of the <see cref="EnterpriseSignInSettings"/> aggregate.</summary>
[ValueObject<Guid>(conversions: Conversions.None)]
public readonly partial struct EnterpriseSignInSettingsId : IStronglyTypedId<EnterpriseSignInSettingsId, Guid>
{
    public static EnterpriseSignInSettingsId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid input)
    {
        return input.Validate<EnterpriseSignInSettingsId>();
    }
}

/// <summary>
/// How users sign in with Active Directory and OpenID Connect. One row; the settings service reloads the
/// <see cref="EnterpriseSettingsCache"/> after it saved a change, so there are no domain events.
/// </summary>
public sealed class EnterpriseSignInSettings : Entity<EnterpriseSignInSettingsId>
{
#pragma warning disable CS8618 // EF Core sets the settings during rehydration.
    private EnterpriseSignInSettings() { } // EF
#pragma warning restore CS8618

    private EnterpriseSignInSettings(ActiveDirectorySettings activeDirectory, OidcSettings oidc)
        : base(EnterpriseSignInSettingsId.New())
    {
        ActiveDirectory = activeDirectory;
        Oidc = oidc;
    }

    public ActiveDirectorySettings ActiveDirectory { get; private set; }

    public OidcSettings Oidc { get; private set; }

    /// <summary>Active Directory and OpenID Connect sign-in off.</summary>
    public static EnterpriseSignInSettings CreateDefault() => new(ActiveDirectorySettings.Disabled, OidcSettings.Disabled);

    public Result UpdateActiveDirectory(ActiveDirectorySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return Apply(ActiveDirectorySettingsValidator.Instance.Validate(settings), () => ActiveDirectory = settings);
    }

    public Result UpdateOidc(OidcSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return Apply(OidcSettingsValidator.Instance.Validate(settings), () => Oidc = settings);
    }

    private static Result Apply(ValidationResult validation, Action replace)
    {
        if (!validation.IsValid)
        {
            return Result.Invalid(validation.AsErrors());
        }

        replace();
        return Result.Success();
    }
}
