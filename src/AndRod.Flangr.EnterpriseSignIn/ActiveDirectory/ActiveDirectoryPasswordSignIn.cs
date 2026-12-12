using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>
/// Checks a typed user name and password against Active Directory, when the directory is switched on. A singleton.
/// </summary>
public sealed class ActiveDirectoryPasswordSignIn(
    EnterpriseSettingsCache settings,
    IActiveDirectoryClient directory
) : IPasswordSignInMethod
{
    private const string NotMapped = "Your account is not in any group that has access to this gateway.";

    /// <returns>
    /// The signed-in user; <see cref="ResultStatus.Unauthorized"/> when the directory is off, the name is no
    /// directory name or the password is wrong; <see cref="ResultStatus.Forbidden"/> for an unmapped account; the
    /// directory's own refusal otherwise, such as <see cref="ResultStatus.Unavailable"/> when it can't be used.
    /// </returns>
    public async Task<Result<AuthenticatedUser>> SignInAsync(string userName, string password, CancellationToken ct)
    {
        // An empty password must never reach the directory: LDAP treats it as an anonymous bind.
        if (string.IsNullOrEmpty(password))
        {
            return Result.Unauthorized();
        }

        ActiveDirectorySettings ad = settings.CurrentOrOff.ActiveDirectory;
        if (!ad.Enabled)
        {
            return Result.Unauthorized();
        }

        Result<DirectoryUserName> parsed = DirectoryUserName.Parse(userName);
        if (!parsed.IsSuccess)
        {
            return Result.Unauthorized();
        }

        Result<DirectoryUser> result = await directory.AuthenticateAsync(ad, parsed.Value, password, ct);
        if (!result.IsSuccess)
        {
            return PassThrough(result);
        }

        DirectoryUser found = result.Value;
        Role? role = GroupRoleMapping.HighestRole(ad.Mappings, found.MemberOf);
        if (role is null)
        {
            return Result.Forbidden(NotMapped);
        }

        return new AuthenticatedUser(
            "ad:" + found.UserName,
            found.UserName,
            found.DisplayName,
            EnterpriseSignInMethods.ActiveDirectory,
            role.Value,
            null
        );
    }

    /// <summary>The directory's refusal, with its status and messages unchanged (Map keeps both of a failure).</summary>
    private static Result<AuthenticatedUser> PassThrough(Result<DirectoryUser> failed) =>
        failed.Map<DirectoryUser, AuthenticatedUser>(_ => throw new InvalidOperationException("Only failures are passed through."));
}
