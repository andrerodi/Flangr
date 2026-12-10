using AndRod.Flangr.LicenseGen.App;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace AndRod.Flangr.Licensing.Tests;

public sealed class IdleShutdownTests
{
    private readonly IHostApplicationLifetime _lifetime = Substitute.For<IHostApplicationLifetime>();
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public async Task LastTabGone_StopsAfterTheGracePeriod()
    {
        using var idle = new IdleShutdown(_lifetime, _time);
        await idle.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);
        await idle.OnConnectionDownAsync(null!, TestContext.Current.CancellationToken);

        _time.Advance(IdleShutdown.Grace - TimeSpan.FromSeconds(1));
        _lifetime.DidNotReceive().StopApplication();

        _time.Advance(TimeSpan.FromSeconds(1));
        _lifetime.Received(1).StopApplication();
    }

    [Fact]
    public async Task ReloadWithinGrace_KeepsRunning()
    {
        using var idle = new IdleShutdown(_lifetime, _time);
        await idle.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);
        await idle.OnConnectionDownAsync(null!, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(2));
        await idle.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);

        _time.Advance(IdleShutdown.Grace * 2);

        _lifetime.DidNotReceive().StopApplication();
    }

    [Fact]
    public async Task OneOfTwoTabsClosed_KeepsRunning()
    {
        using var idle = new IdleShutdown(_lifetime, _time);
        await idle.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);
        await idle.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);
        await idle.OnConnectionDownAsync(null!, TestContext.Current.CancellationToken);

        _time.Advance(IdleShutdown.Grace * 2);

        _lifetime.DidNotReceive().StopApplication();
    }
}
