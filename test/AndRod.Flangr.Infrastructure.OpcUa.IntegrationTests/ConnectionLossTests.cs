using AndRod.Flangr.Application.DataPoints;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Domain.DataPoints;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Infrastructure.OpcUa.IntegrationTests.Client;
using AndRod.Flangr.Infrastructure.OpcUa.IntegrationTests.Server;
using Ardalis.Result;

namespace AndRod.Flangr.Infrastructure.OpcUa.IntegrationTests;

/// <summary>
/// The connection to the server is lost while a data source is subscribed, as when a PLC is switched off, or its
/// password is changed while the client is connected.
/// </summary>
public sealed class ConnectionLossTests : IAsyncLifetime
{
    // Parts of the log message templates.
    private const string LOGINS_STOPPED = "not logging in again with the same credentials";
    private const string ACTIVATE_FAILED = "SESSION ACTIVATE failed";

    private static readonly Dictionary<string, string> Users = new() { ["operator"] = "operator-password" };

    private static readonly string Temperature = TestOpcUaServerOptions.Temperature.Name;

    private TestClient _client = new();
    private TestOpcUaServer _server = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = await TestOpcUaServer.StartAsync(cancellationToken: Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task ConnectionLost_YieldsBadDataPointThenCurrentValueAfterReconnect()
    {
        await using IDataSourceConnector connector = await ConnectAsync(
            TestClient.CreateSource(_server, TestOpcUaServerOptions.Temperature)
        );
        await using IAsyncEnumerator<DataPoint> stream = connector.SubscribeAsync(Ct).GetAsyncEnumerator(Ct);
        await stream.FirstMatchAsync(p => p.Quality == DataQuality.Good, "before the outage");

        await _server.StopAsync();

        DataPoint lost = await stream.FirstMatchAsync(p => p.Quality == DataQuality.Bad, "while disconnected");
        Assert.Equal(TestOpcUaServer.PathOf(Temperature), lost.Path);
        Assert.Null(lost.Value);

        await _server.RestartAsync(cancellationToken: Ct);

        // Not changed on the server: the current value must still replace the bad one.
        DataPoint restored = await stream.FirstMatchAsync(
            p => p.Quality == DataQuality.Good,
            "with the current value after reconnecting"
        );
        Assert.Equal(TestOpcUaServerOptions.Temperature.InitialValue.AsBoxedObject(), restored.Value);
        await TestWait.UntilAsync(
            () => _server.NodeManager.DataSourceSubscriptionCount == 1,
            "one subscription runs on the server"
        );
    }

    [Fact]
    public async Task LoginRejectedOnReconnect_StopsLoggingInUntilTheDelayPassed()
    {
        await _server.RestartAsync(new TestOpcUaServerOptions { Users = Users }, Ct);
        TimeSpan loginRetryDelay = TimeSpan.FromSeconds(10);
        await ReplaceClientAsync(new TestClient(loginRetryDelay: loginRetryDelay));
        await using IDataSourceConnector connector = await ConnectAsync(
            TestClient.CreateSource(_server, [TestOpcUaServer.PathOf(Temperature)], "operator", "operator-password")
        );
        using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        IAsyncEnumerator<DataPoint> stream = connector.SubscribeAsync(reading.Token).GetAsyncEnumerator(reading.Token);
        await stream.FirstMatchAsync(p => p.Quality == DataQuality.Good, "before the password changed");

        // As when the password is changed on the server while the client is connected.
        await _server.RestartAsync(
            _server.Options with
            {
                Users = new Dictionary<string, string> { ["operator"] = "changed-password" },
            },
            Ct
        );
        await stream.FirstMatchAsync(p => p.Quality == DataQuality.Bad, "while the login is rejected");
        // Read on, as a pipeline does: the connector only moves the data source to a new session while it is read.
        // Without that, only the outdated managed session would log in again, about 30 s after it gave up.
        Task readingOn = ReadToEndAsync(stream, reading.Token);

        try
        {
            await _client.Logs.WaitForAsync(LOGINS_STOPPED);
            int loginsBefore = _server.Logs.Count(ACTIVATE_FAILED);

            // The managed session keeps reconnecting and the connector keeps trying to open a new session, but
            // neither may log in before the delay passed.
            await Task.Delay(loginRetryDelay * 0.7, Ct);
            Assert.Equal(loginsBefore, _server.Logs.Count(ACTIVATE_FAILED));
            Assert.True(
                loginsBefore <= 6,
                $"Logged in {loginsBefore} times before stopping; the login gate allows two reconnect attempts."
            );

            // Logs in again once the delay passed, and is rejected again.
            await _client.Logs.WaitForAsync(LOGINS_STOPPED, count: 2);
        }
        finally
        {
            await reading.CancelAsync();
            await readingOn;
        }
    }

    /// <summary>Reads <paramref name="stream"/> until it ends or is cancelled, then disposes it.</summary>
    private static async Task ReadToEndAsync(IAsyncEnumerator<DataPoint> stream, CancellationToken cancellationToken)
    {
        try
        {
            while (await stream.MoveNextAsync()) { }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            await stream.DisposeAsync();
        }
    }

    private async Task ReplaceClientAsync(TestClient client)
    {
        await _client.DisposeAsync();
        _client = client;
    }

    private async Task<IDataSourceConnector> ConnectAsync(OpcUaDataSource source)
    {
        IDataSourceConnector connector = _client.CreateConnector(source);
        Result result = await connector.ConnectAsync(Ct);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));

        return connector;
    }
}
