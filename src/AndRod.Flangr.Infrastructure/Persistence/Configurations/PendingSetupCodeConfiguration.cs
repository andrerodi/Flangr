using AndRod.Flangr.Application.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AndRod.Flangr.Infrastructure.Persistence.Configurations;

internal sealed class PendingSetupCodeConfiguration : IEntityTypeConfiguration<PendingSetupCode>
{
    public void Configure(EntityTypeBuilder<PendingSetupCode> builder)
    {
        builder.ToTable("SetupCodes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Hash).HasMaxLength(32).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
    }
}
