using AndRod.Flangr.Plugins;
using AndRod.Flangr.Plugins.DataSources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AndRod.Flangr.Web.TestPlugin;

/// <summary>The test plugin's own tables, in the gateway's database with its own migrations history.</summary>
public sealed class TestPluginDbContext(DbContextOptions<TestPluginDbContext> options) : DbContext(options)
{
    public const string HISTORY_TABLE = "__TestPluginMigrationsHistory";

    public DbSet<TestNote> Notes => Set<TestNote>();

    public DbSet<TestSource> Sources => Set<TestSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestNote>().ToTable("TestPlugin_Notes");

        PluginContext.MapCoreDataSources(modelBuilder);
        modelBuilder.Entity<TestSource>(b =>
        {
            b.ToTable("TestPlugin_Sources");
            b.HasKey(s => s.SourceId);
            b.Property(s => s.Address).HasMaxLength(200);
            // Deleted with the core's source, by the database.
            b.HasOne<CoreDataSource>()
                .WithOne()
                .HasForeignKey<TestSource>(s => s.SourceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>The settings of a <c>test-source</c> data source, one row per source.</summary>
public sealed class TestSource
{
    public Guid SourceId { get; set; }
    public string Address { get; set; } = "";
}

public sealed class TestNote
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Only for <c>dotnet ef migrations add</c>.</summary>
public sealed class TestPluginDbContextFactory : IDesignTimeDbContextFactory<TestPluginDbContext>
{
    public TestPluginDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<TestPluginDbContext>()
                .UseSqlite("Data Source=design.db", x => x.MigrationsHistoryTable(TestPluginDbContext.HISTORY_TABLE))
                .Options
        );
}
