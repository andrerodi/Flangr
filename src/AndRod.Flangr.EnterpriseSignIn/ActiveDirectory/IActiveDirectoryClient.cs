using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>A user the directory has just confirmed.</summary>
/// <param name="UserName">The account name (sAMAccountName), or the typed name if the directory has none.</param>
/// <param name="DisplayName">The display name, or the user name if the directory has none.</param>
/// <param name="MemberOf">The configured group names the user belongs to.</param>
/// <param name="UnresolvedGroups">The configured group names that were not found in the directory.</param>
public sealed record DirectoryUser(
    string UserName,
    string DisplayName,
    IReadOnlySet<string> MemberOf,
    IReadOnlyList<string> UnresolvedGroups
);

/// <summary>Talks to Active Directory over LDAP.</summary>
public interface IActiveDirectoryClient
{
    /// <summary>Checks the password of a directory user and reads their group membership.</summary>
    /// <returns>
    /// The user; <see cref="ResultStatus.Unauthorized"/> for an unknown user or a wrong password;
    /// <see cref="ResultStatus.Forbidden"/> for a disabled or locked account; <see cref="ResultStatus.Unavailable"/>
    /// when the server can't be reached, TLS fails or the service account can't sign in (the message names the cause
    /// and never a password).
    /// </returns>
    Task<Result<DirectoryUser>> AuthenticateAsync(
        ActiveDirectorySettings settings,
        DirectoryUserName user,
        string password,
        CancellationToken ct
    );

    /// <summary>Whether exactly one directory user has this name.</summary>
    Task<Result<bool>> UserExistsAsync(
        ActiveDirectorySettings settings,
        DirectoryUserName user,
        CancellationToken ct
    );
}
