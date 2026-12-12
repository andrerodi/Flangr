using AndRod.Flangr.Base.Domain.ValueObjects;
using Ardalis.Result;
using FluentValidation;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>The OpenID Connect sign-in settings as the settings page sends them.</summary>
/// <param name="NewClientSecret">The new client secret; null or empty keeps the stored one.</param>
public sealed record OidcSettingsInput(
    bool Enabled,
    string DisplayName,
    string Authority,
    string ClientId,
    string? NewClientSecret,
    string Scopes,
    string RoleClaim,
    IReadOnlyList<GroupRoleMapping> Mappings
)
{
    // The secret must not end up in logs.
    public override string ToString() =>
        $"{nameof(OidcSettingsInput)} {{ Enabled = {Enabled}, DisplayName = {DisplayName}, Authority = {Authority}, ClientId = {ClientId}, Scopes = {Scopes}, RoleClaim = {RoleClaim}, Mappings = {Mappings?.Count} }}";

    /// <summary>
    /// The form as settings. A blank secret keeps <paramref name="stored"/>'s, but only for the same authority: the
    /// stored secret is never sent to another authority.
    /// </summary>
    internal Result<OidcSettings> ToSettings(OidcSettings stored)
    {
        Secret secret = stored.ClientSecret;
        if (string.IsNullOrWhiteSpace(NewClientSecret))
        {
            if (
                !secret.IsEmpty
                && !string.Equals(Authority.Trim(), stored.Authority.Trim(), StringComparison.OrdinalIgnoreCase)
            )
            {
                return Result.Invalid(
                    new ValidationError(
                        nameof(NewClientSecret),
                        "Enter the client secret again because the authority changed."
                    )
                );
            }
        }
        else
        {
            Result<Secret> created = Secret.Create(NewClientSecret);
            if (!created.IsSuccess)
            {
                return Result.Invalid(created.ValidationErrors);
            }

            secret = created.Value;
        }

        return new OidcSettings(
            Enabled,
            DisplayName.Trim(),
            Authority.Trim(),
            ClientId.Trim(),
            secret,
            Scopes.Trim(),
            RoleClaim.Trim(),
            Mappings
        );
    }
}

/// <summary>Guards what the mapping onto the settings needs; the settings rules live in the settings validators.</summary>
internal sealed class OidcSettingsInputValidator : AbstractValidator<OidcSettingsInput>
{
    public static readonly OidcSettingsInputValidator Instance = new();

    public OidcSettingsInputValidator()
    {
        RuleFor(x => x.DisplayName).NotNull();
        RuleFor(x => x.Authority).NotNull();
        RuleFor(x => x.ClientId).NotNull();
        RuleFor(x => x.Scopes).NotNull();
        RuleFor(x => x.RoleClaim).NotNull();
        RuleFor(x => x.Mappings).NotNull().WithMessage("Group mappings are required.");
    }
}
