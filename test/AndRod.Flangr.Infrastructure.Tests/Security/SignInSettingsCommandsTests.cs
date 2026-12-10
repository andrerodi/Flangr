using System.Reflection;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Security.Settings.GetSignInSettings;
using AndRod.Flangr.Application.Security.Settings.UpdateSessionLimits;
using AndRod.Flangr.Application.Users.CreateLocalUser;
using AndRod.Flangr.Base.Domain.ValueObjects;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public sealed class SignInSettingsCommandsTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<SignInSettings> StoredAsync()
    {
        using AppDbContext db = _host.Db.CreateContext();
        return await db.SignInSettings.AsNoTracking().SingleAsync(Ct);
    }

    private async Task<SignInSnapshot> CacheAsync()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        SignInSettingsCache cache = scope.ServiceProvider.GetRequiredService<SignInSettingsCache>();
        return cache.Current;
    }

    private async Task LoadCacheAsync()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        await scope.ServiceProvider.GetRequiredService<SignInSettingsCache>().LoadAsync(Ct);
    }

    [Fact]
    public async Task UpdateSessionLimits_Saved_CacheShowsNewLimits()
    {
        await LoadCacheAsync();
        SessionLimits limits = new(TimeSpan.FromHours(1), null);

        Result result = await _host.SendAsync(new UpdateSessionLimitsCommand(limits.IdleTimeout, limits.MaxSessionLength));

        Assert.True(result.IsSuccess);
        Assert.Equal(limits, (await CacheAsync()).SessionLimits);
        Assert.Equal(limits, (await StoredAsync()).SessionLimits);
    }

    [Fact]
    public async Task UpdateSessionLimits_TooShort_ReturnsInvalid()
    {
        Result result = await _host.SendAsync(new UpdateSessionLimitsCommand(TimeSpan.FromMinutes(1), null));

        Assert.Equal(ResultStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task Get_ShowsSettingsAndLocalAccounts()
    {
        await _host.SendAsync(new CreateLocalUserCommand("root", "Root", Role.Admin, "a-long-enough-password"));
        await _host.SendAsync(new CreateLocalUserCommand("eve", "Eve", Role.Viewer, "a-long-enough-password"));

        Result<SignInSettingsView> result = await _host.QueryAsync(new GetSignInSettingsQuery());

        Assert.True(result.IsSuccess);
        SignInSettingsView view = result.Value;
        Assert.Equal(SessionLimits.Default, view.SessionLimits);
        Assert.Equal(2, view.LocalUserCount);
        Assert.Equal(["root"], view.LocalAdminNames);
    }

    [Fact]
    public void Get_NeverReturnsSecrets()
    {
        List<string> offenders = [];
        Visit(typeof(SignInSettingsView), []);

        Assert.Empty(offenders);

        void Visit(Type type, HashSet<Type> seen)
        {
            if (!seen.Add(type))
            {
                return;
            }

            foreach (PropertyInfo property in type.GetProperties())
            {
                Type propertyType = property.PropertyType;
                bool named =
                    property.Name.EndsWith("Password", StringComparison.Ordinal)
                    || property.Name.EndsWith("Secret", StringComparison.Ordinal);
                if (propertyType == typeof(Secret) || (propertyType == typeof(string) && named))
                {
                    offenders.Add($"{type.Name}.{property.Name}");
                }

                if (propertyType.Namespace?.StartsWith("AndRod", StringComparison.Ordinal) == true && propertyType.IsClass)
                {
                    Visit(propertyType, seen);
                }
            }
        }
    }

    [Fact]
    public async Task AsEngineer_AllSettingsMessages_AreForbidden()
    {
        _host.AsUser(new CurrentUser("e", "eng", "Eng", SignInMethod.Local, Role.Engineer));

        Assert.Equal(ResultStatus.Forbidden, (await _host.QueryAsync(new GetSignInSettingsQuery())).Status);
        Assert.Equal(ResultStatus.Forbidden, (await _host.SendAsync(new UpdateSessionLimitsCommand(null, null))).Status);
    }
}
