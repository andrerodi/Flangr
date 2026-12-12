using AndRod.Flangr.Infrastructure.Persistence.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AndRod.Flangr.Infrastructure.Tests.Persistence;

/// <summary>A plugin's own context with encrypted secrets gets one model per key ring, as the core's does.</summary>
public sealed class SecretProtectorModelCacheKeyFactoryTests
{
    private static readonly IDataProtectionProvider Shared = new EphemeralDataProtectionProvider();

    [Fact]
    public void OtherContext_SameProvider_SharesOneModel()
    {
        using ProtectedContext first = new(Shared);
        using ProtectedContext second = new(Shared);

        Assert.Same(first.Model, second.Model);
    }

    [Fact]
    public void OtherContext_DifferentProviders_DoNotShareAModel()
    {
        using ProtectedContext first = new(Shared);
        using ProtectedContext second = new(new EphemeralDataProtectionProvider());

        Assert.NotSame(first.Model, second.Model);
    }

    private sealed class ProtectedContext(IDataProtectionProvider provider) : DbContext, ISecretProtectedDbContext
    {
        public IDataProtectionProvider DataProtectionProvider { get; } = provider;

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder
                .UseSqlite("Data Source=:memory:")
                .ReplaceService<IModelCacheKeyFactory, SecretProtectorModelCacheKeyFactory>();
    }
}
