using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Persistence;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Settings;

/// <summary>
/// The plugin's settings and Active Directory services on an in-memory SQLite database created by its migrations,
/// and a fake directory. Uses the types this project
/// references, not an installed plugin.
/// </summary>
public sealed class EnterpriseTestHost : IAsyncDisposable
{
    /// <summary>
    /// In-memory key ring shared by all tests: the EF model is cached per data protection provider, so a new provider
    /// per test would rebuild it every time.
    /// </summary>
    public static readonly IDataProtectionProvider DataProtection = new EphemeralDataProtectionProvider();

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _services;

    public EnterpriseTestHost()
    {
        _connection.Open();

        ServiceCollection services = new();
        services.AddSingleton(DataProtection);
        services.AddDbContext<EnterpriseSignInDbContext>(UseDatabase);
        services.AddSingleton<EnterpriseSettingsCache>();
        services.AddScoped<EnterpriseSettingsService>();
        services.AddLogging();
        services.AddSingleton(Directory);
        services.AddSingleton<ActiveDirectoryPasswordSignIn>();
        services.AddSingleton<ActiveDirectorySessionCheck>();
        services.AddSingleton<DirectoryNameClashCheck>();
        services.AddSingleton<OidcSessionCheck>();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using EnterpriseSignInDbContext db = CreateContext();
        db.Database.Migrate();
    }

    public EnterpriseSettingsCache Cache => _services.GetRequiredService<EnterpriseSettingsCache>();

    /// <summary>The fake directory the plugin's Active Directory services talk to.</summary>
    public IActiveDirectoryClient Directory { get; } = Substitute.For<IActiveDirectoryClient>();

    /// <summary>A singleton the host registered.</summary>
    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>A fresh context, so reads really come from the database.</summary>
    /// <param name="dataProtection">Key ring to use; defaults to <see cref="DataProtection"/>.</param>
    public EnterpriseSignInDbContext CreateContext(IDataProtectionProvider? dataProtection = null)
    {
        DbContextOptionsBuilder<EnterpriseSignInDbContext> options = new();
        UseDatabase(options);
        return new EnterpriseSignInDbContext(options.Options, dataProtection ?? DataProtection);
    }

    // As the gateway's database is used: with the plugin's own migrations history table.
    private void UseDatabase(DbContextOptionsBuilder options) =>
        options.UseSqlite(_connection, x => x.MigrationsHistoryTable(EnterpriseSignInDbContext.HISTORY_TABLE));

    /// <summary>Runs <paramref name="call"/> with the service of a new scope, as one request does.</summary>
    public async Task<T> WithServiceAsync<T>(Func<EnterpriseSettingsService, Task<T>> call)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<EnterpriseSettingsService>());
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
