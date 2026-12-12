using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>What a test sign-in against the Active Directory form found.</summary>
/// <param name="PasswordOk">Whether the directory accepted the user and the password.</param>
/// <param name="MatchedGroups">The mapped groups the user is in.</param>
/// <param name="UnresolvedGroups">The mapped groups the directory has no single match for.</param>
/// <param name="Role">The role the user would get, or null when no mapped group matches.</param>
/// <param name="Problem">What went wrong, or null.</param>
public sealed record ActiveDirectoryTestReport(
    bool PasswordOk,
    string? DisplayName,
    IReadOnlyList<string> MatchedGroups,
    IReadOnlyList<string> UnresolvedGroups,
    Role? Role,
    string? Problem
);

/// <summary>
/// Reads and saves the enterprise sign-in settings for the settings page; scoped. Saving reloads the <see cref="EnterpriseSettingsCache"/> afterwards. Who may call it is up to the page.
/// </summary>
public sealed class EnterpriseSettingsService(
    EnterpriseSignInDbContext db,
    EnterpriseSettingsCache cache,
    IActiveDirectoryClient directory
)
{
    private const string WrongPassword = "The user name or password is wrong.";
    private const string AccountRefused = "The account is disabled or locked.";
    private const string NotReachable = "Could not reach the directory server, or its certificate is not trusted.";
    private const string NotMapped = "The user is not in any mapped group, so sign-in would be refused.";

    /// <summary>The stored settings, secrets included; the defaults when nothing is stored yet.</summary>
    public async Task<EnterpriseSnapshot> GetAsync(CancellationToken ct)
    {
        EnterpriseSignInSettings settings =
            await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? EnterpriseSignInSettings.CreateDefault();
        return new EnterpriseSnapshot(settings.ActiveDirectory, settings.Oidc);
    }

    public async Task<Result> UpdateActiveDirectoryAsync(ActiveDirectorySettingsInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Refused(ActiveDirectorySettingsInputValidator.Instance.Validate(input)) is { } refused)
        {
            return refused;
        }

        EnterpriseSignInSettings settings = await db.LoadOrAddDefaultAsync(tracked: true, ct);
        Result<ActiveDirectorySettings> form = input.ToSettings(settings.ActiveDirectory);
        if (!form.IsSuccess)
        {
            return Result.Invalid(form.ValidationErrors);
        }

        // Without one every directory sign-in would fail. Not part of ToSettings: a test of the form may still run.
        if (form.Value.Enabled && form.Value.ServiceAccountPassword.IsEmpty)
        {
            return Result.Invalid(
                new ValidationError(nameof(input.NewServiceAccountPassword), "Enter the service account password.")
            );
        }

        return await SaveIfAsync(settings.UpdateActiveDirectory(form.Value), ct);
    }

    public async Task<Result> UpdateOidcAsync(OidcSettingsInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Refused(OidcSettingsInputValidator.Instance.Validate(input)) is { } refused)
        {
            return refused;
        }

        EnterpriseSignInSettings settings = await db.LoadOrAddDefaultAsync(tracked: true, ct);
        Result<OidcSettings> form = input.ToSettings(settings.Oidc);
        if (!form.IsSuccess)
        {
            return Result.Invalid(form.ValidationErrors);
        }

        return await SaveIfAsync(settings.UpdateOidc(form.Value), ct);
    }

    /// <summary>
    /// Signs a user in against the unsaved form to see what would happen. Saves nothing and works while the form is
    /// still switched off. An empty password in the form falls back to the stored one, for the same server only.
    /// </summary>
    /// <returns>
    /// The report, also when the directory refused the user; <see cref="ResultStatus.Invalid"/> for a form that
    /// could not be used.
    /// </returns>
    public async Task<Result<ActiveDirectoryTestReport>> TestActiveDirectoryAsync(
        ActiveDirectorySettingsInput input,
        string userName,
        string password,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Refused(ActiveDirectorySettingsInputValidator.Instance.Validate(input)) is { } refused)
        {
            return Result.Invalid(refused.ValidationErrors);
        }

        if (string.IsNullOrEmpty(userName))
        {
            return Result.Invalid(new ValidationError(nameof(userName), "A user name is required."));
        }

        // An empty password would be an anonymous bind.
        if (string.IsNullOrEmpty(password))
        {
            return Result.Invalid(new ValidationError(nameof(password), "A password is required."));
        }

        EnterpriseSignInSettings stored =
            await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? EnterpriseSignInSettings.CreateDefault();

        Result<ActiveDirectorySettings> built = input.ToSettings(stored.ActiveDirectory);
        if (!built.IsSuccess)
        {
            return Result.Invalid(built.ValidationErrors);
        }

        // Checked as if switched on, so the connection details are required; the form may still be off when tested.
        ActiveDirectorySettings form = built.Value;
        Result check = EnterpriseSignInSettings.CreateDefault().UpdateActiveDirectory(form with { Enabled = true });
        if (!check.IsSuccess)
        {
            return Result.Invalid(check.ValidationErrors);
        }

        Result<DirectoryUserName> name = DirectoryUserName.Parse(userName);
        if (!name.IsSuccess)
        {
            return Result.Invalid(name.ValidationErrors);
        }

        Result<DirectoryUser> found = await directory.AuthenticateAsync(form, name.Value, password, ct);

        return found.Status switch
        {
            ResultStatus.Ok => Report(form, found.Value),
            ResultStatus.Unauthorized => Failed(WrongPassword),
            ResultStatus.Forbidden => Failed(AccountRefused),
            ResultStatus.Unavailable => Failed(found.Errors.FirstOrDefault() ?? NotReachable),
            _ => Failed("The directory could not be used."),
        };
    }

    private static ActiveDirectoryTestReport Report(ActiveDirectorySettings form, DirectoryUser user)
    {
        Role? role = GroupRoleMapping.HighestRole(form.Mappings, user.MemberOf);
        return new ActiveDirectoryTestReport(
            true,
            user.DisplayName,
            user.MemberOf.Order(StringComparer.OrdinalIgnoreCase).ToList(),
            user.UnresolvedGroups,
            role,
            role is null ? NotMapped : null
        );
    }

    private static ActiveDirectoryTestReport Failed(string problem) => new(false, null, [], [], null, problem);

    /// <summary>Invalid for a form that cannot be read; null to go on.</summary>
    private static Result? Refused(ValidationResult validation) =>
        validation.IsValid ? null : Result.Invalid(validation.AsErrors());

    /// <summary>Saves when the settings accepted the change, then reloads the cache; an invalid change is returned as it is.</summary>
    private async Task<Result> SaveIfAsync(Result applied, CancellationToken ct)
    {
        if (!applied.IsSuccess)
        {
            return applied;
        }

        await db.SaveChangesAsync(ct);
        // Committed: the reload must not be cancelled with the request.
        await cache.LoadAsync(CancellationToken.None);
        return Result.Success();
    }
}
