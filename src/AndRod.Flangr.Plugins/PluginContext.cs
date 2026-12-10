using AndRod.Flangr.Plugins.DataSources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AndRod.Flangr.Plugins;

/// <summary>What a plugin gets to register its services.</summary>
public sealed class PluginContext(
    IServiceCollection services,
    IConfiguration configuration,
    IHostEnvironment environment,
    Action<DbContextOptionsBuilder, string> useAppDatabase
)
{
    public IServiceCollection Services { get; } = services;

    public IConfiguration Configuration { get; } = configuration;

    public IHostEnvironment Environment { get; } = environment;

    /// <summary>The core's database, with this plugin's own migrations history table.</summary>
    public void UseAppDatabase(DbContextOptionsBuilder options, string migrationsHistoryTable) =>
        useAppDatabase(options, migrationsHistoryTable);

    /// <summary>
    /// Maps the core's <c>DataSources</c> table as <see cref="CoreDataSource"/>, left out of the plugin's migrations,
    /// so a settings table can declare its foreign key, e.g.
    /// <c>b.HasOne&lt;CoreDataSource&gt;().WithOne().HasForeignKey&lt;MySettings&gt;(s =&gt; s.SourceId)</c>
    /// <c>.OnDelete(DeleteBehavior.Cascade)</c>:
    /// the database then deletes the settings with the source, even while the plugin is not installed.
    /// Static, so <c>OnModelCreating</c> and design-time factories can call it.
    /// </summary>
    public static void MapCoreDataSources(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<CoreDataSource>(b =>
        {
            b.ToTable("DataSources", t => t.ExcludeFromMigrations());
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
        });
    }
}
