using AndRod.Flangr.EnterpriseSignIn.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>An immutable copy of the enterprise sign-in settings, safe to share across threads.</summary>
public sealed record EnterpriseSnapshot(ActiveDirectorySettings ActiveDirectory, OidcSettings Oidc);

/// <summary>
/// The enterprise sign-in settings in memory, so every request can read them without the database. A singleton: it
/// reads through a scope of its own and never holds a DbContext.
/// </summary>
public sealed class EnterpriseSettingsCache(IServiceScopeFactory scopes)
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile EnterpriseSnapshot? _current;

    /// <summary>Raised after the settings were reloaded.</summary>
    public event Action? Changed;

    /// <summary>Everything off: what requests act on while the settings could not be loaded.</summary>
    public static readonly EnterpriseSnapshot Off = new(ActiveDirectorySettings.Disabled, OidcSettings.Disabled);

    /// <summary>The latest settings; <see cref="LoadAsync"/> must have run once.</summary>
    public EnterpriseSnapshot Current =>
        _current ?? throw new InvalidOperationException("The enterprise sign-in settings are not loaded yet.");

    /// <summary>
    /// The latest settings, or <see cref="Off"/> while they are not loaded: the plugin failed to start (its migration
    /// or <see cref="LoadAsync"/> threw), yet its services, the OpenID Connect handler among them, stay registered.
    /// What runs on a request reads this, so a broken plugin acts as switched off instead of failing every request.
    /// </summary>
    public EnterpriseSnapshot CurrentOrOff => _current ?? Off;

    /// <summary>Whether the settings were loaded.</summary>
    public bool IsLoaded => _current is not null;

    /// <summary>Reads the settings from the database; creates the default row when there is none.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _loading.WaitAsync(cancellationToken);
        try
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            EnterpriseSignInDbContext db = scope.ServiceProvider.GetRequiredService<EnterpriseSignInDbContext>();

            EnterpriseSignInSettings settings = await db.LoadOrAddDefaultAsync(tracked: false, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            _current = new EnterpriseSnapshot(settings.ActiveDirectory, settings.Oidc);
        }
        finally
        {
            _loading.Release();
        }

        Changed?.Invoke();
    }
}
