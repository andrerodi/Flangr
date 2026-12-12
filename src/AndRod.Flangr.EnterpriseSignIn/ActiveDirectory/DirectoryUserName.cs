using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>A user name as typed on the sign-in page, ready to look up in the directory.</summary>
/// <param name="Name">The account name (<c>jdoe</c>) or the user principal name (<c>jdoe@corp.local</c>).</param>
/// <param name="IsUserPrincipalName">Whether <paramref name="Name"/> is a user principal name.</param>
public readonly record struct DirectoryUserName(string Name, bool IsUserPrincipalName)
{
    /// <summary>
    /// Reads <c>jdoe</c>, <c>CORP\jdoe</c> (the domain is dropped) or <c>jdoe@corp.local</c>.
    /// </summary>
    /// <returns><see cref="ResultStatus.Invalid"/> for an empty name or a bare wildcard.</returns>
    public static Result<DirectoryUserName> Parse(string typed)
    {
        string name = typed?.Trim() ?? string.Empty;

        int backslash = name.IndexOf('\\');
        if (backslash >= 0)
        {
            name = name[(backslash + 1)..].Trim();
        }

        if (name.Length == 0 || name.All(c => c == '*'))
        {
            return Result.Invalid(new ValidationError("A user name is required."));
        }

        return new DirectoryUserName(name, name.Contains('@'));
    }
}
