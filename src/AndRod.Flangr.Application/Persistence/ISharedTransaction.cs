using Microsoft.EntityFrameworkCore;

namespace AndRod.Flangr.Application.Persistence;

/// <summary>
/// Lets a plugin's <see cref="DbContext"/> work on the core's database connection and in its current transaction,
/// e.g. the one every command runs in. Without it, a plugin writing on a connection of its own waits for the
/// command's transaction and SQLite reports the database as locked. Scoped.
/// </summary>
public interface ISharedTransaction
{
    /// <summary>
    /// Points <paramref name="pluginContext"/> at the core's connection and, if one is open, at its transaction.
    /// Call it before the plugin context touches the database, e.g. at the start of
    /// <c>IDataSourceKindService.SaveSettingsAsync</c> and <c>LoadSettingsAsync</c>; calling it again is harmless.
    /// </summary>
    void Join(DbContext pluginContext);
}
