using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AndRod.Flangr.Infrastructure.Persistence.Configurations.DataSources;

internal sealed class DataSourceVariableEntityConfiguration : IEntityTypeConfiguration<DataSourceVariable>
{
    public void Configure(EntityTypeBuilder<DataSourceVariable> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Path).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(DataSourceVariable.MaxNameLength).IsRequired();

        // Backs the "no duplicate paths" rule of DataSource.AddVariableEndpoint.
        builder.HasIndex(DataSourceEntityConfiguration.DATA_SOURCE_ID, nameof(DataSourceVariable.Path)).IsUnique();

        builder
            .HasDiscriminator<string>("EndpointType")
            .HasValue<OpcUaDataSourceVariable>("OpcUa")
            .HasValue<PluginDataSourceVariable>("Plugin");
    }
}
