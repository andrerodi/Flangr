using System.Text.Json;
using System.Text.Json.Serialization;
using AndRod.Flangr.Infrastructure.Persistence.Secrets;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AndRod.Flangr.EnterpriseSignIn.Persistence;

/// <summary>
/// The plugin's table in the gateway's database, with its own migrations history. Its secrets are encrypted like the
/// core's, with the gateway's key ring.
/// </summary>
public sealed class EnterpriseSignInDbContext(
    DbContextOptions<EnterpriseSignInDbContext> options,
    IDataProtectionProvider dataProtectionProvider
) : DbContext(options), ISecretProtectedDbContext
{
    public const string HISTORY_TABLE = "__EnterpriseSignInMigrations";

    // The plugin's own purpose: its secrets cannot be read as the core's, nor the other way round.
    // Stored identifier from before the rename to Flangr: changing it makes stored secrets unreadable.
    private const string SECRET_PURPOSE = "AndRod.Flangr.EnterpriseSignIn.Secrets.v1";

    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    /// <inheritdoc />
    public IDataProtectionProvider DataProtectionProvider { get; } = dataProtectionProvider;

    public DbSet<EnterpriseSignInSettings> Settings => Set<EnterpriseSignInSettings>();

    /// <summary>The settings row; the default row is added (not saved) when there is none yet.</summary>
    /// <param name="tracked">Whether a row that is found is tracked, to change it.</param>
    public async Task<EnterpriseSignInSettings> LoadOrAddDefaultAsync(bool tracked, CancellationToken ct)
    {
        IQueryable<EnterpriseSignInSettings> query = tracked ? Settings : Settings.AsNoTracking();
        EnterpriseSignInSettings? settings = await query.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = EnterpriseSignInSettings.CreateDefault();
            Settings.Add(settings);
        }

        return settings;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // The model depends on the secret protector, see SecretProtectorModelCacheKeyFactory.
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, SecretProtectorModelCacheKeyFactory>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EnterpriseSignInSettings>(Configure);
        modelBuilder.ApplySecretProtection(DataProtectionProvider.CreateProtector(SECRET_PURPOSE));
    }

    private static void Configure(EntityTypeBuilder<EnterpriseSignInSettings> builder)
    {
        builder.ToTable("EnterpriseSignIn_Settings");
        builder.HasKey(x => x.Id);
        builder
            .Property(x => x.Id)
            .HasConversion(id => id.Value, value => EnterpriseSignInSettingsId.From(value))
            .ValueGeneratedNever();

        // Owned records share the table. Their Secrets are encrypted by ApplySecretProtection.
        builder.OwnsOne(
            x => x.ActiveDirectory,
            ad =>
            {
                ad.Property(x => x.Security).HasConversion<string>();
                // Declared so EF maps the Secret as a property, not as an owned type; encrypted at rest.
                ad.Property(x => x.ServiceAccountPassword).IsRequired();
                MapMappings(ad.Property(x => x.Mappings));
            }
        );
        builder.Navigation(x => x.ActiveDirectory).IsRequired();

        builder.OwnsOne(
            x => x.Oidc,
            oidc =>
            {
                oidc.Property(x => x.ClientSecret).IsRequired();
                MapMappings(oidc.Property(x => x.Mappings));
            }
        );
        builder.Navigation(x => x.Oidc).IsRequired();
    }

    /// <summary>Stores the mapping list as one JSON column.</summary>
    private static void MapMappings(PropertyBuilder<IReadOnlyList<GroupRoleMapping>> property)
    {
        property
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<List<GroupRoleMapping>>(v, JsonOptions)!,
                new ValueComparer<IReadOnlyList<GroupRoleMapping>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, m) => HashCode.Combine(h, m)),
                    v => v.ToList()
                )
            )
            .HasColumnType("TEXT")
            .IsRequired();
    }
}

/// <summary>Only for <c>dotnet ef migrations add</c>.</summary>
public sealed class EnterpriseSignInDbContextFactory : IDesignTimeDbContextFactory<EnterpriseSignInDbContext>
{
    public EnterpriseSignInDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<EnterpriseSignInDbContext>()
                .UseSqlite("Data Source=design.db", x => x.MigrationsHistoryTable(EnterpriseSignInDbContext.HISTORY_TABLE))
                .Options,
            new EphemeralDataProtectionProvider()
        );
}
