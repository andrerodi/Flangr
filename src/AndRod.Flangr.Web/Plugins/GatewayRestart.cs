namespace AndRod.Flangr.Web.Plugins;

/// <summary>Restarts the gateway, so plugins uploaded since its start are installed.</summary>
public interface IGatewayRestart
{
    void Restart();
}

/// <summary>
/// Stops the app with a non-zero exit code; the systemd unit's <c>Restart=on-failure</c> starts it again. Run by
/// hand (<c>dotnet run</c>), it just stops.
/// </summary>
internal sealed class GatewayRestart(IHostApplicationLifetime lifetime) : IGatewayRestart
{
    /// <summary>EX_TEMPFAIL: a stop meant to be followed by a start.</summary>
    public const int EXIT_CODE = 75;

    public void Restart()
    {
        Environment.ExitCode = EXIT_CODE;
        lifetime.StopApplication();
    }
}
