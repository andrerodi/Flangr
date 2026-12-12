namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>Reads the account flags of a directory user.</summary>
internal static class UserAccountControl
{
    private const int AccountDisabled = 0x2;
    private const int Lockout = 0x10;

    /// <summary>
    /// Whether the account is disabled (<c>userAccountControl</c> bit 0x2) or locked out
    /// (<c>msDS-User-Account-Control-Computed</c> bit 0x10).
    /// </summary>
    public static bool IsDisabledOrLocked(int userAccountControl, int? computed) =>
        (userAccountControl & AccountDisabled) != 0 || ((computed ?? 0) & Lockout) != 0;
}
