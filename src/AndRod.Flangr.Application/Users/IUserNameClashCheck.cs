namespace AndRod.Flangr.Application.Users;

/// <summary>
/// Warns when a new local account would share its name with a user of another sign-in method, which the local
/// account would then hide. Every registered check runs; none registered means no warning.
/// </summary>
public interface IUserNameClashCheck
{
    /// <summary>The warning to show, or null when the name is free. Never throws for an unreachable directory.</summary>
    Task<string?> FindClashAsync(string userName, CancellationToken ct);
}
