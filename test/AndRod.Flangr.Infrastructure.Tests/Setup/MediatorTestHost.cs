using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DependencyInjection;
using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Base.DependencyInjection;
using AndRod.Flangr.Domain.DependencyInjection;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using AndRod.Flangr.Infrastructure.Licensing;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Persistence.Events;
using AndRod.Flangr.Infrastructure.Tests.Persistence;
using AndRod.Flangr.Licensing;
using Ardalis.Result;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AndRod.Flangr.Infrastructure.Tests.Setup;

/// <summary>
/// The real mediator (with the authorization and validation pipeline, signed in as an Admin unless a test says otherwise) over a real SQLite database; each message runs in a scope of
/// its own, as the web app sends them.
/// </summary>
public sealed class MediatorTestHost : IAsyncDisposable
{
    private static readonly CurrentUser DefaultUser = new("test-admin", "admin", "Admin", SignInMethod.Local, Role.Admin);

    private const string TestKeyPassphrase = "test-passphrase";

    /// <summary>The key pair test licenses are signed with; made once, as generating one is slow.</summary>
    public static readonly LicenseKeyPair TestKeys = LicenseKeys.Generate(TestKeyPassphrase);

    private readonly ServiceProvider _provider;
    private CurrentUser? _user = DefaultUser;

    /// <param name="configure">Adds further services, e.g. domain event handlers.</param>
    /// <param name="db">The database to use; a new in-memory one by default.</param>
    public MediatorTestHost(Action<IServiceCollection>? configure = null, SqliteDb? db = null)
    {
        Db = db ?? new SqliteDb();
        ServiceCollection services = new();
        services.AddLogging().AddBase().AddDomainServices().AddApplicationServices();
        // As AddInfrastructure does: domain events are dispatched after commit.
        services.AddScoped<DomainEventDispatchInterceptor>();
        services.AddScoped(sp => Db.CreateContext(sp.GetRequiredService<DomainEventDispatchInterceptor>()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddLocalAccounts();
        // The license state is a substitute (no license unless a test says otherwise); uploads verify for real, against the test key.
        UseLicense(LicenseInfo.None(InstallationId.New()));
        services.AddSingleton(License);
        services.AddSingleton(Verifier);
        services.AddSingleton<StoredLicenseCache>();
        services.AddSingleton<IStoredLicenseCache>(sp => sp.GetRequiredService<StoredLicenseCache>());
        configure?.Invoke(services);
        _provider = services.BuildServiceProvider(validateScopes: true);
    }

    public SqliteDb Db { get; }

    /// <summary>What the license state answers; set it with <see cref="UseLicense"/>.</summary>
    public ILicense License { get; } = Substitute.For<ILicense>();

    /// <summary>A verifier that trusts licenses signed with <see cref="TestKeys"/>.</summary>
    public ILicenseVerifier Verifier { get; } = new LicenseVerifier(TestKeys.PublicKey);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Makes the license state answer <paramref name="info"/> from now on.</summary>
    public MediatorTestHost UseLicense(LicenseInfo info)
    {
        License.GetAsync(default).ReturnsForAnyArgs(info);
        return this;
    }

    public IServiceProvider Services => _provider;

    /// <summary>Creates scopes of this host's services, for background services that make their own.</summary>
    public IServiceScopeFactory Scopes => _provider.GetRequiredService<IServiceScopeFactory>();

    /// <summary>The real license state over this host's database, verifying against <see cref="TestKeys"/>.</summary>
    public LicenseService CreateLicenseService() => new(Scopes, Verifier);

    /// <summary>The id of the stored installation; stores one first if there is none.</summary>
    public async Task<InstallationId> InstallationIdAsync()
    {
        await using AppDbContext db = Db.CreateContext();
        Installation? installation = await db.Installations.FirstOrDefaultAsync(Ct);
        if (installation is null)
        {
            installation = Installation.Create();
            db.Installations.Add(installation);
            await db.SaveChangesAsync(Ct);
        }

        return installation.Id;
    }

    /// <summary>A license signed with <see cref="TestKeys"/>, with updates through <paramref name="updatesUntil"/>.</summary>
    public static string SignLicense(
        InstallationId installation,
        DateOnly updatesUntil,
        IReadOnlyCollection<string> features,
        string customer = "Test Customer"
    ) =>
        LicenseFile.Sign(
            new LicenseRequest(customer, null, installation.Value, updatesUntil, features),
            TestKeys.EncryptedPrivateKey,
            TestKeyPassphrase
        );

    /// <summary>A license for this host's installation (stored first if there is none), signed with <see cref="TestKeys"/>.</summary>
    public async Task<string> SignLicenseAsync(DateOnly updatesUntil, IReadOnlyCollection<string> features) =>
        SignLicense(await InstallationIdAsync(), updatesUntil, features);

    /// <summary>Signs in as <paramref name="user"/> for the messages sent from now on; <c>null</c> sends them anonymously.</summary>
    public MediatorTestHost AsUser(CurrentUser? user)
    {
        _user = user;
        return this;
    }

    /// <summary>A scope signed in as the current user, for tests that use services directly.</summary>
    public AsyncServiceScope CreateServiceScope() => CreateScope();

    private AsyncServiceScope CreateScope()
    {
        AsyncServiceScope scope = _provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserAccessor>().User = _user;
        return scope;
    }

    public async Task<TResponse> SendAsync<TResponse>(ICommand<TResponse> command)
    {
        await using AsyncServiceScope scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, Ct);
    }

    public async Task<TResponse> QueryAsync<TResponse>(IQuery<TResponse> query)
    {
        await using AsyncServiceScope scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, Ct);
    }

    /// <summary>Stores <paramref name="entities"/> directly, without the commands.</summary>
    public void Seed(params object[] entities)
    {
        using AppDbContext db = Db.CreateContext();
        db.AddRange(entities);
        db.SaveChanges();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        Db.Dispose();
    }
}
