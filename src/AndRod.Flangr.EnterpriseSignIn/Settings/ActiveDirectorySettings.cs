using AndRod.Flangr.Base.Domain.ValueObjects;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>How the connection to the directory is secured.</summary>
public enum DirectorySecurity
{
    Ldaps,
    StartTls,
}

/// <summary>Settings for signing in with Active Directory (LDAP).</summary>
public sealed record ActiveDirectorySettings(
    bool Enabled,
    string Host,
    int Port,
    DirectorySecurity Security,
    string SearchBase,
    string ServiceAccount,
    Secret ServiceAccountPassword,
    IReadOnlyList<GroupRoleMapping> Mappings
)
{
    /// <summary>Active Directory sign-in off, with nothing filled in.</summary>
    public static readonly ActiveDirectorySettings Disabled = new(
        false,
        string.Empty,
        636,
        DirectorySecurity.Ldaps,
        string.Empty,
        string.Empty,
        Secret.Empty,
        []
    );
}
