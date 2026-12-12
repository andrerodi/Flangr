using AndRod.Flangr.Base.Domain.ValueObjects;
using Ardalis.Result;
using FluentValidation;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>The Active Directory sign-in settings as the settings page sends them.</summary>
/// <param name="NewServiceAccountPassword">The new password; null or empty keeps the stored one.</param>
public sealed record ActiveDirectorySettingsInput(
    bool Enabled,
    string Host,
    int Port,
    DirectorySecurity Security,
    string SearchBase,
    string ServiceAccount,
    string? NewServiceAccountPassword,
    IReadOnlyList<GroupRoleMapping> Mappings
)
{
    // The password must not end up in logs.
    public override string ToString() =>
        $"{nameof(ActiveDirectorySettingsInput)} {{ Enabled = {Enabled}, Host = {Host}, Port = {Port}, Security = {Security}, SearchBase = {SearchBase}, ServiceAccount = {ServiceAccount}, Mappings = {Mappings?.Count} }}";

    /// <summary>
    /// The form as settings. A blank password keeps <paramref name="stored"/>'s, but only for the same server: the
    /// stored password is never sent to another host.
    /// </summary>
    internal Result<ActiveDirectorySettings> ToSettings(ActiveDirectorySettings stored)
    {
        Secret password = stored.ServiceAccountPassword;
        if (string.IsNullOrWhiteSpace(NewServiceAccountPassword))
        {
            bool sameServer =
                string.Equals(Host.Trim(), stored.Host, StringComparison.OrdinalIgnoreCase)
                && Port == stored.Port
                && Security == stored.Security;
            if (!sameServer && !password.IsEmpty)
            {
                return Result.Invalid(
                    new ValidationError(
                        nameof(NewServiceAccountPassword),
                        "Enter the service account password again because the server changed."
                    )
                );
            }
        }
        else
        {
            Result<Secret> created = Secret.Create(NewServiceAccountPassword);
            if (!created.IsSuccess)
            {
                return Result.Invalid(created.ValidationErrors);
            }

            password = created.Value;
        }

        return new ActiveDirectorySettings(
            Enabled,
            Host.Trim(),
            Port,
            Security,
            SearchBase.Trim(),
            ServiceAccount.Trim(),
            password,
            Mappings
        );
    }
}

/// <summary>Guards what the mapping onto the settings needs; the settings rules live in the settings validators.</summary>
internal sealed class ActiveDirectorySettingsInputValidator : AbstractValidator<ActiveDirectorySettingsInput>
{
    public static readonly ActiveDirectorySettingsInputValidator Instance = new();

    public ActiveDirectorySettingsInputValidator()
    {
        RuleFor(x => x.Host).NotNull();
        RuleFor(x => x.SearchBase).NotNull();
        RuleFor(x => x.ServiceAccount).NotNull();
        RuleFor(x => x.Mappings).NotNull().WithMessage("Group mappings are required.");
    }
}
