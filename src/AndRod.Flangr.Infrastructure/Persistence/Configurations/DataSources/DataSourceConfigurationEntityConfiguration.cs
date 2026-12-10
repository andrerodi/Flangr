using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AndRod.Flangr.Infrastructure.Persistence.Configurations.DataSources;

internal sealed class DataSourceConfigurationEntityConfiguration : IEntityTypeConfiguration<DataSourceConfiguration>
{
    public void Configure(EntityTypeBuilder<DataSourceConfiguration> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder
            .HasDiscriminator<string>("ConfigurationType")
            .HasValue<OpcUaDataSourceConfiguration>("OpcUa")
            .HasValue<PluginDataSourceConfiguration>("Plugin");
    }
}

internal sealed class OpcUaDataSourceConfigurationEntityConfiguration
    : IEntityTypeConfiguration<OpcUaDataSourceConfiguration>
{
    public void Configure(EntityTypeBuilder<OpcUaDataSourceConfiguration> builder)
    {
        builder.Property(x => x.EndpointUrl).IsRequired();
        builder.Property(x => x.SecurityPolicy).IsRequired();
        // Explicit names keep the column names stable (shared TPH table).
        builder.Property(x => x.UserName).HasColumnName("UserName").IsRequired();
        // Encrypted at rest: AppDbContext applies SecretValueConverter to every Secret property.
        builder.Property(x => x.Password).HasColumnName("Password").IsRequired();
    }
}
