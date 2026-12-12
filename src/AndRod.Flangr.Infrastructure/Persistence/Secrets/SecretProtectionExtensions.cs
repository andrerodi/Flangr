using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Secret = AndRod.Flangr.Base.Domain.ValueObjects.Secret;

namespace AndRod.Flangr.Infrastructure.Persistence.Secrets;

public static class SecretProtectionExtensions
{
    /// <summary>
    /// Encrypts every <see cref="Secret"/> property in the model, so a new secret can never be stored
    /// in plain text by forgetting to configure it.
    /// </summary>
    public static ModelBuilder ApplySecretProtection(this ModelBuilder modelBuilder, IDataProtector protector)
    {
        SecretValueConverter converter = new(protector);

        IEnumerable<IMutableProperty> secretProperties = modelBuilder
            .Model.GetEntityTypes()
            .SelectMany(t => t.GetDeclaredProperties())
            .Where(p => p.ClrType == typeof(Secret))
            .ToList();

        foreach (IMutableProperty property in secretProperties)
        {
            property.SetValueConverter(converter);
        }

        return modelBuilder;
    }
}

/// <summary>
/// A context whose model encrypts secrets with <see cref="SecretProtectionExtensions.ApplySecretProtection"/>.
/// A plugin's own context implements it to get one model per key ring from
/// <see cref="SecretProtectorModelCacheKeyFactory"/>, as the core's context does.
/// </summary>
public interface ISecretProtectedDbContext
{
    /// <summary>The provider the context's secret protector is created from.</summary>
    IDataProtectionProvider DataProtectionProvider { get; }
}

/// <summary>
/// EF Core builds the model once per context type and caches it. The <see cref="SecretValueConverter"/>
/// holds an <see cref="IDataProtector"/>, so contexts with different data protection providers must not share
/// a model; otherwise every context would silently use the protector of the first one.
/// The key is the provider, not the protector: <see cref="IDataProtectionProvider.CreateProtector(string)"/>
/// returns a new instance on every call, which would build a new model per context. In production the
/// provider is a singleton, so this yields exactly one model.
/// </summary>
public sealed class SecretProtectorModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) =>
        context is ISecretProtectedDbContext protectedContext
            ? (context.GetType(), protectedContext.DataProtectionProvider, designTime)
            : (context.GetType(), designTime);
}
