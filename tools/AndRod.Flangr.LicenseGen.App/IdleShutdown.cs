using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AndRod.Flangr.LicenseGen.App;

/// <summary>
/// Stops the app when no browser tab has been connected for <see cref="Grace"/>, so closing the tab closes the app.
/// A reload reconnects well within the grace period.
/// </summary>
public sealed class IdleShutdown(IHostApplicationLifetime lifetime, TimeProvider time) : CircuitHandler, IDisposable
{
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(20);

    private readonly Lock _gate = new();
    private int _connections;
    private ITimer? _timer;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _connections++;
            _timer?.Dispose();
            _timer = null;
        }

        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _connections = Math.Max(0, _connections - 1);
            if (_connections == 0)
            {
                _timer?.Dispose();
                _timer = time.CreateTimer(_ => lifetime.StopApplication(), null, Grace, Timeout.InfiniteTimeSpan);
            }
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
        }
    }
}
