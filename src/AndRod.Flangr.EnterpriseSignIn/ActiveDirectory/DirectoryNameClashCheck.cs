using AndRod.Flangr.Application.Users;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>
/// Warns when a new local account gets the name of a directory user, whom it would hide. No warning when Active Directory
/// is off, the settings are not loaded, or the directory can't be reached: the directory never
/// makes this fail. A singleton.
/// </summary>
public sealed class DirectoryNameClashCheck(
    EnterpriseSettingsCache settings,
    IActiveDirectoryClient directory,
    ILogger<DirectoryNameClashCheck> logger
) : IUserNameClashCheck
{
    private const string Clash = "An Active Directory user with this name exists. This local account will hide it.";

    public async Task<string?> FindClashAsync(string userName, CancellationToken ct)
    {
        try
        {
            // Off while the settings are not loaded (the plugin failed to start); inside the try all the same, so
            // nothing here can keep the local account from being created.
            ActiveDirectorySettings ad = settings.CurrentOrOff.ActiveDirectory;
            Result<DirectoryUserName> name = DirectoryUserName.Parse(userName);
            if (!ad.Enabled || !name.IsSuccess)
            {
                return null;
            }

            Result<bool> exists = await directory.UserExistsAsync(ad, name.Value, ct);
            return exists.IsSuccess && exists.Value ? Clash : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Only a warning: it must never keep the account from being created.
            logger.LogWarning(ex, "Could not check the directory for a user with the new local account's name.");
            return null;
        }
    }
}
