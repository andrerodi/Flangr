namespace AndRod.Flangr.Application.Security;

/// <summary>
/// The stored <see cref="ISetupCode"/> of a fresh install: only its SHA-256 hash, so the database (or a backup of
/// it) does not reveal the code. At most one row exists, and only until the first administrator is created.
/// </summary>
public sealed class PendingSetupCode
{
    /// <summary>The id of the one row.</summary>
    public const int SINGLE_ID = 1;

    public int Id { get; init; } = SINGLE_ID;

    /// <summary>SHA-256 of the code without dash, in uppercase.</summary>
    public required byte[] Hash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
