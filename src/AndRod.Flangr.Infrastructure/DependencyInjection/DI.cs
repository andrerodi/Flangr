using System.Security.Cryptography.X509Certificates;
using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Infrastructure.Licensing;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Persistence.Events;
using AndRod.Flangr.Infrastructure.Persistence.Secrets;
using FluentValidation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AndRod.Flangr.Infrastructure.DependencyInjection;

public static class DI
{
    /// <summary>
    /// Application name shared by every instance that must read the same secrets. Data Protection
    /// isolates key usage per application name, so changing it makes stored secrets unreadable.
    /// </summary>
    // Stored identifier from before the rename to Flangr: changing it makes every protected secret and key unreadable.
    public const string DATA_PROTECTION_APPLICATION_NAME = "AndRod.Solutions";

    /// <summary>
    /// Adds the <see cref="AppDbContext"/> (also as <see cref="IAppDbContext"/> for the application handlers)
    /// ASP.NET Core Data Protection, which encrypts secrets at rest, and the local accounts (see <see cref="LocalAccountsDI.AddLocalAccounts"/>). Domain events raised on aggregates are
    /// handed to the registered <see cref="Mediator.INotificationHandler{TNotification}"/>s once their changes are
    /// committed, each handler in a DI scope of its own.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureDbContext">Configures the database provider, e.g. <c>o => o.UseNpgsql(...)</c>.</param>
    /// <param name="keyOptions">Where the key ring is stored and how it is protected.</param>
    /// <param name="configureDataProtection">Optional further Data Protection settings, e.g. the key lifetime.</param>
    /// <exception cref="ValidationException"><paramref name="keyOptions"/> is invalid, e.g. an unknown storage.</exception>
    /// <exception cref="InvalidOperationException">
    /// The key certificate is missing while keys exist, or it could not be created.
    /// </exception>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext,
        DataProtectionKeyOptions keyOptions,
        Action<IDataProtectionBuilder>? configureDataProtection = null
    )
    {
        ArgumentNullException.ThrowIfNull(configureDbContext);
        ArgumentNullException.ThrowIfNull(keyOptions);

        // Fail at startup, not when the first secret is read. A missing certificate is created on the first start.
        DataProtectionCertificate.EnsureExists(keyOptions);
        DataProtectionKeyOptionsValidator.Instance.ValidateAndThrow(keyOptions);

        IDataProtectionBuilder dataProtection = services
            .AddDataProtection()
            .SetApplicationName(DATA_PROTECTION_APPLICATION_NAME);

        PersistKeys(services, dataProtection, keyOptions);
        ProtectKeys(dataProtection, keyOptions);
        configureDataProtection?.Invoke(dataProtection);

        // Scoped like the context: it holds the domain events of that context's save and transaction.
        services.AddLogging();
        services.TryAddScoped<DomainEventDispatchInterceptor>();
        services.AddDbContext<AppDbContext>(
            (sp, o) =>
            {
                configureDbContext(o);
                o.AddInterceptors(sp.GetRequiredService<DomainEventDispatchInterceptor>());
            }
        );
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        // Lets plugin contexts write in the same connection and transaction, see ISharedTransaction.
        services.TryAddScoped<ISharedTransaction, SharedTransaction>();

        // Local users (needs AddBase for the Argon2 hasher, as the web app calls it).
        services.AddLocalAccounts();

        // Offline: license files are checked against the embedded public key only.
        services.TryAddSingleton<ILicenseVerifier>(new LicenseVerifier(LicensePublicKey.Value));
        // The stored license text for plugins; the app loads it at start, and it reloads when a license is stored.
        services.TryAddSingleton<StoredLicenseCache>();
        services.TryAddSingleton<IStoredLicenseCache>(sp => sp.GetRequiredService<StoredLicenseCache>());
        services.TryAddSingleton<IStoredLicense>(sp => sp.GetRequiredService<StoredLicenseCache>());

        return services;
    }

    private static void PersistKeys(
        IServiceCollection services,
        IDataProtectionBuilder dataProtection,
        DataProtectionKeyOptions keyOptions
    )
    {
        switch (keyOptions.Storage)
        {
            case KeyStorageKind.FileSystem:
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyOptions.KeyDirectory!));
                break;

            case KeyStorageKind.Sqlite:
                string connectionString = keyOptions.SqliteConnectionString!;
                services.AddDbContext<DataProtectionKeysDbContext>(o => o.UseSqlite(connectionString));
                services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(
                    sp => new EnsureDataProtectionKeysDatabaseCreated(
                        sp.GetRequiredService<IServiceScopeFactory>(),
                        connectionString
                    )
                );
                dataProtection.PersistKeysToDbContext<DataProtectionKeysDbContext>();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(keyOptions), keyOptions.Storage, null);
        }
    }

    private static void ProtectKeys(IDataProtectionBuilder dataProtection, DataProtectionKeyOptions keyOptions)
    {
        switch (keyOptions.Protection)
        {
            case KeyProtectionKind.Certificate:
                dataProtection.ProtectKeysWithCertificate(LoadCertificate(keyOptions.Certificate!));
                break;

            case KeyProtectionKind.Dpapi:
                // Validated above; the check also satisfies the platform analyzer.
                if (!OperatingSystem.IsWindows())
                {
                    throw new PlatformNotSupportedException("DPAPI key protection is only available on Windows.");
                }

                dataProtection.ProtectKeysWithDpapi(keyOptions.DpapiProtectToLocalMachine);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(keyOptions), keyOptions.Protection, null);
        }

        // Independent of the current protection, so switching e.g. from a certificate to DPAPI keeps old keys readable.
        if (keyOptions.PreviousCertificates.Count > 0)
        {
            dataProtection.UnprotectKeysWithAnyCertificate([
                .. keyOptions.PreviousCertificates.Select(LoadCertificate),
            ]);
        }
    }

    private static X509Certificate2 LoadCertificate(CertificateFileOptions certificate) =>
        X509CertificateLoader.LoadPkcs12FromFile(certificate.Path, certificate.Password);
}
