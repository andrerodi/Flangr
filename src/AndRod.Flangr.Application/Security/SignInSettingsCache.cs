using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Security;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Application.Security;

/// <summary>An immutable copy of the sign-in settings, safe to share across threads.</summary>
public sealed record SignInSnapshot(SessionLimits SessionLimits);

/// <summary>
/// The sign-in settings in memory, so every request can read them without the database. A singleton: it reads
/// through a scope of its own and never holds a DbContext.
/// </summary>
public sealed class SignInSettingsCache(IServiceScopeFactory scopes)
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile SignInSnapshot? _current;

    /// <summary>Raised after the settings were reloaded.</summary>
    public event Action? Changed;

    /// <summary>The latest settings; <see cref="LoadAsync"/> must have run once.</summary>
    public SignInSnapshot Current =>
        _current ?? throw new InvalidOperationException("The sign-in settings are not loaded yet.");

    /// <summary>Reads the settings from the database; creates the default row when there is none.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _loading.WaitAsync(cancellationToken);
        try
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

            SignInSettings? settings = await db.SignInSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            if (settings is null)
            {
                settings = SignInSettings.CreateDefault();
                db.SignInSettings.Add(settings);
                await db.SaveChangesAsync(cancellationToken);
            }

            _current = new SignInSnapshot(settings.SessionLimits);
        }
        finally
        {
            _loading.Release();
        }

        Changed?.Invoke();
    }
}

/// <summary>Reloads the <see cref="SignInSettingsCache"/> once the new settings are committed.</summary>
internal sealed class ReloadSignInSettingsCache(SignInSettingsCache cache) : INotificationHandler<SignInSettingsChanged>
{
    public async ValueTask Handle(SignInSettingsChanged notification, CancellationToken cancellationToken) =>
        await cache.LoadAsync(CancellationToken.None);
}
