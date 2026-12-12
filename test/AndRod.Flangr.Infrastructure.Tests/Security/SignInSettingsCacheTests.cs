using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public class SignInSettingsCacheTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LoadAsync_EmptyDatabase_CreatesDefaults()
    {
        await using MediatorTestHost host = new();
        await using AsyncServiceScope scope = host.CreateServiceScope();
        SignInSettingsCache cache = scope.ServiceProvider.GetRequiredService<SignInSettingsCache>();

        await cache.LoadAsync(Ct);

        Assert.Equal(new SessionLimits(TimeSpan.FromHours(8), TimeSpan.FromHours(24)), cache.Current.SessionLimits);
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IAppDbContext>().SignInSettings.CountAsync(Ct));
    }

    [Fact]
    public async Task SavingSettings_ReloadsTheCache_AndRaisesChanged()
    {
        await using MediatorTestHost host = new();
        await using AsyncServiceScope scope = host.CreateServiceScope();
        SignInSettingsCache cache = scope.ServiceProvider.GetRequiredService<SignInSettingsCache>();
        await cache.LoadAsync(Ct);
        int changed = 0;
        cache.Changed += () => changed++;

        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        SignInSettings settings = await db.SignInSettings.SingleAsync(Ct);
        SessionLimits limits = new(TimeSpan.FromMinutes(5), null);
        Assert.True(settings.UpdateSessionLimits(limits).IsSuccess);
        await db.SaveChangesAsync(Ct);

        Assert.Equal(limits, cache.Current.SessionLimits);
        Assert.Equal(1, changed);
    }
}
