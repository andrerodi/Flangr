using System.Data.Common;
using AndRod.Flangr.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AndRod.Flangr.Infrastructure.Persistence;

/// <summary>Shares the connection and current transaction of the scope's <see cref="AppDbContext"/>.</summary>
internal sealed class SharedTransaction(AppDbContext db) : ISharedTransaction
{
    public void Join(DbContext pluginContext)
    {
        ArgumentNullException.ThrowIfNull(pluginContext);

        DbConnection connection = db.Database.GetDbConnection();
        if (!ReferenceEquals(pluginContext.Database.GetDbConnection(), connection))
        {
            // Not owned by the plugin context, so disposing it leaves the core's connection open.
            pluginContext.Database.SetDbConnection(connection, contextOwnsConnection: false);
        }

        // Read on every call: the plugin context may outlive one transaction of the scope and start the next.
        DbTransaction? transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        if (!ReferenceEquals(pluginContext.Database.CurrentTransaction?.GetDbTransaction(), transaction))
        {
            pluginContext.Database.UseTransaction(transaction);
        }
    }
}
