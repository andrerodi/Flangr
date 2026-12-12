using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using AndRod.Flangr.Infrastructure.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public sealed class SetupCodeStoreTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new(services => services.AddSetupCode());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private SetupCodeStore Store() => _host.Services.GetRequiredService<SetupCodeStore>();

    /// <summary>A second instance over the same database, as after a restart.</summary>
    private SetupCodeStore Restarted() => new(_host.Scopes, NullLogger<SetupCodeStore>.Instance, TimeProvider.System);

    private async Task<List<PendingSetupCode>> StoredAsync()
    {
        await using AsyncServiceScope scope = _host.Scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAppDbContext>().SetupCodes.AsNoTracking().ToListAsync(Ct);
    }

    [Fact]
    public async Task EnsureAsync_NoAdmin_CreatesA10CharacterCode_AndStoresOnlyItsHash()
    {
        string? code = await Store().EnsureAsync(Ct);

        Assert.NotNull(code);
        string plain = code.Replace("-", "");
        Assert.Equal(10, plain.Length);
        Assert.All(plain, c => Assert.Contains(c, SetupCodeStore.Alphabet));
        Assert.True(Store().IsActive);
        Assert.True(Store().Matches(code));

        PendingSetupCode stored = Assert.Single(await StoredAsync());
        Assert.Equal(32, stored.Hash.Length);
        Assert.DoesNotContain(plain, Convert.ToHexString(stored.Hash));
    }

    [Fact]
    public async Task EnsureAsync_AfterARestart_KeepsTheSameCode()
    {
        string code = (await Store().EnsureAsync(Ct))!;

        SetupCodeStore restarted = Restarted();
        string? again = await restarted.EnsureAsync(Ct);

        Assert.Null(again);
        Assert.True(restarted.IsActive);
        Assert.True(restarted.Matches(code));
        Assert.Single(await StoredAsync());
    }

    [Fact]
    public async Task EnsureAsync_EnabledAdminExists_IsInactiveAndDeletesTheStoredCode()
    {
        await Store().EnsureAsync(Ct);
        _host.Seed(new LocalUser { UserName = "admin", Role = Role.Admin, IsEnabled = true });

        await Store().EnsureAsync(Ct);

        Assert.False(Store().IsActive);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task EnsureAsync_OnlyADisabledAdmin_CreatesACode()
    {
        _host.Seed(new LocalUser { UserName = "admin", Role = Role.Admin, IsEnabled = false });

        Assert.NotNull(await Store().EnsureAsync(Ct));
        Assert.True(Store().IsActive);
    }

    [Fact]
    public async Task RenewAsync_ReplacesTheCode()
    {
        string old = (await Store().EnsureAsync(Ct))!;

        string renewed = await Store().RenewAsync(Ct);

        Assert.False(Store().Matches(old));
        Assert.True(Store().Matches(renewed));
        Assert.Single(await StoredAsync());
    }

    [Fact]
    public async Task Matches_IgnoresCaseDashAndByteOrderMark()
    {
        string code = (await Store().EnsureAsync(Ct))!;

        Assert.True(Store().Matches(code));
        Assert.True(Store().Matches(code.Replace("-", "").ToLowerInvariant()));
        Assert.True(Store().Matches("﻿" + code + " "));
        Assert.False(Store().Matches("AAAAA-AAAAA"));
        Assert.False(Store().Matches(""));

        Store().Consume();
        Assert.False(Store().Matches(code));
    }
}
