using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AndRod.Flangr.Application.DataPoints;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DataTargets;
using AndRod.Flangr.Application.Routes.Running;
using AndRod.Flangr.Base.Domain.Entities;
using AndRod.Flangr.Domain.DataPoints;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.DataTargets.Mqtt;
using AndRod.Flangr.Domain.Routes;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Ardalis.Result;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AndRod.Flangr.Application.Tests.Routes;

public sealed class RouteRunnerTests : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly OpcUaDataSource _source = OpcUaDataSource.Create("Line 1");
    private readonly MqttDataTarget _targetA = Target("Broker A");
    private readonly MqttDataTarget _targetB = Target("Broker B");
    private readonly FakeConnectorFactory _connectors = new();
    private readonly FakePublisherFactory _publishers = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly RouteId _routeId = RouteId.New();
    private readonly FakeLogger<RouteRunner> _logger = new();
    private readonly RouteRunner _runner;

    public RouteRunnerTests()
    {
        _runner = new RouteRunner(
            Substitute.For<IServiceScopeFactory>(),
            new DataSourceConnectorProvider([_connectors]),
            new DataTargetPublisherProvider([_publishers]),
            new RouteMetrics(_services.GetRequiredService<IMeterFactory>()),
            Options.Create(
                new RouteRunnerOptions
                {
                    RetryDelay = TimeSpan.FromMilliseconds(10),
                    MaxRetryDelay = TimeSpan.FromMilliseconds(50),
                }
            ),
            _logger
        );
    }

    [Fact]
    public async Task Apply_PublishesEveryValueOfTheSourceToEveryTarget()
    {
        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);
        FakeConnector connector = await _connectors.NextAsync();

        DataPoint first = Point(1.0);
        DataPoint second = Point(2.0);
        connector.Push(first);
        connector.Push(second);

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 2 && _publishers.PublishedTo(_targetB) == 2);
        Assert.Equal([first, second], _publishers.For(_targetA).Published);
        Assert.Equal([first, second], _publishers.For(_targetB).Published);
    }

    [Fact]
    public async Task Apply_CountsEveryValueOfTheSourceAsForwardedByEachOfItsRoutes()
    {
        RouteId other = RouteId.New();
        using MetricCollector<long> forwarded = new(
            _services.GetRequiredService<IMeterFactory>(),
            RouteMetrics.METER_NAME,
            "flangr.route.datapoints.forwarded"
        );

        await _runner.ApplyAsync([new SourceDefinition(_source, [_targetA], ["Route 1", "Route 2"], [_routeId, other])]);
        FakeConnector connector = await _connectors.NextAsync();
        connector.Push(Point(1.0));
        connector.Push(Point(2.0));

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 2);
        IReadOnlyList<CollectedMeasurement<long>> measurements = forwarded.GetMeasurementSnapshot();
        Assert.Equal(2, measurements.Count(m => (string?)m.Tags[RouteMetrics.TAG_ROUTE_ID] == _routeId.Value.ToString()));
        Assert.Equal(2, measurements.Count(m => (string?)m.Tags[RouteMetrics.TAG_ROUTE_ID] == other.Value.ToString()));
    }

    [Fact]
    public async Task Apply_RetriesATargetThatCannotConnectAndPublishesTheBufferedValues()
    {
        _publishers.ConnectResults.Enqueue(Result.Unavailable("down"));
        _publishers.ConnectResults.Enqueue(Result.Unavailable("still down"));

        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector connector = await _connectors.NextAsync();
        DataPoint point = Point(1.0);
        connector.Push(point);

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1);
        Assert.Equal(3, _publishers.For(_targetA).ConnectCalls);
    }

    [Fact]
    public async Task Apply_ReconnectsToTheSourceWhenItsStreamEnds()
    {
        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector first = await _connectors.NextAsync();
        first.EndStream();

        FakeConnector second = await _connectors.NextAsync();
        DataPoint point = Point(1.0);
        second.Push(point);

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1);
        await WaitUntil(() => first.Disposed);
    }

    [Fact]
    public async Task Apply_WithoutPublisherForATarget_StillPublishesToTheOthers()
    {
        _publishers.Unsupported.Add(_targetB.Id);

        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);
        FakeConnector connector = await _connectors.NextAsync();
        connector.Push(Point(1.0));

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1);
    }

    [Fact]
    public async Task Apply_WithoutTheSource_StopsItAndClosesItsConnections()
    {
        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector connector = await _connectors.NextAsync();
        await WaitUntil(() => _publishers.Created.Count == 1);

        await _runner.ApplyAsync([]);

        Assert.True(connector.Disposed);
        Assert.True(_publishers.For(_targetA).Disposed);
        Assert.Empty(_runner.Running);
    }

    [Fact]
    public async Task Apply_WithAnUnchangedSource_KeepsItRunning()
    {
        SourceDefinition definition = Definition(_targetA);
        await _runner.ApplyAsync([definition]);
        FakeConnector connector = await _connectors.NextAsync();

        await _runner.ApplyAsync([definition with { }]);

        Assert.False(connector.Disposed);
        Assert.Single(_runner.Running);
    }

    [Fact]
    public async Task Apply_AddingATarget_KeepsTheSourceConnected()
    {
        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector connector = await _connectors.NextAsync();

        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);
        DataPoint point = Point(1.0);
        connector.Push(point);

        await WaitUntil(() => _publishers.PublishedTo(_targetB) == 1);
        Assert.Equal([point], _publishers.For(_targetB).Published);
        Assert.False(connector.Disposed);
        Assert.Null(_connectors.TryNext());
    }

    [Fact]
    public async Task Apply_RemovingATarget_StopsOnlyItsPublisher()
    {
        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);
        FakeConnector connector = await _connectors.NextAsync();
        connector.Push(Point(1.0));
        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1 && _publishers.PublishedTo(_targetB) == 1);

        await _runner.ApplyAsync([Definition(_targetA)]);

        Assert.True(_publishers.For(_targetB).Disposed);
        Assert.False(connector.Disposed);

        connector.Push(Point(2.0));
        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 2);
        Assert.Equal(1, _publishers.PublishedTo(_targetB));
        Assert.False(_publishers.For(_targetA).Disposed);
        Assert.Null(_connectors.TryNext());
    }

    [Fact]
    public async Task Apply_ChangedTargetSettings_ReconnectsOnlyThatPublisher()
    {
        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);
        FakeConnector connector = await _connectors.NextAsync();
        await WaitUntil(() => _publishers.Created.Count == 2);
        FakePublisher firstA = _publishers.For(_targetA);
        FakePublisher firstB = _publishers.For(_targetB);

        SetVersion(_targetA, 2);
        await _runner.ApplyAsync([Definition(_targetA, _targetB)]);

        await WaitUntil(() => _publishers.Created.Count(p => p.TargetId == _targetA.Id) == 2);
        Assert.True(firstA.Disposed);
        Assert.False(firstB.Disposed);
        Assert.Same(firstB, _publishers.For(_targetB));
        Assert.False(connector.Disposed);
        Assert.Null(_connectors.TryNext());

        connector.Push(Point(1.0));
        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1 && _publishers.PublishedTo(_targetB) == 1);
    }

    [Fact]
    public async Task Apply_ChangedSourceSettings_ReconnectsTheSource()
    {
        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector first = await _connectors.NextAsync();

        SetVersion(_source, 2);
        await _runner.ApplyAsync([Definition(_targetA)]);

        Assert.True(first.Disposed);
        FakeConnector second = await _connectors.NextAsync();
        second.Push(Point(1.0));
        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1);
    }

    [Fact]
    public async Task Apply_ChangedRouteNamesOnly_ChangesNothing()
    {
        SourceDefinition definition = Definition(_targetA, _targetB);
        await _runner.ApplyAsync([definition]);
        FakeConnector connector = await _connectors.NextAsync();
        await WaitUntil(() => _publishers.Created.Count == 2);

        await _runner.ApplyAsync([definition with { RouteNames = ["Renamed"] }]);

        Assert.False(connector.Disposed);
        Assert.Null(_connectors.TryNext());
        Assert.Equal(2, _publishers.Created.Count);
        Assert.All(_publishers.Created, p => Assert.False(p.Disposed));
        Assert.Equal(["Renamed"], Assert.Single(_runner.Running).RouteNames);
    }

    [Fact]
    public async Task Apply_DropsValuesBelowATargetsMinimumQuality()
    {
        MqttDataTarget lenient = MqttDataTarget.Create(
            "Lenient",
            MqttDataTargetConfiguration.Create(
                new Uri("mqtt://localhost"),
                [MqttTopicLevel.Literal("plant")],
                DataQuality.Uncertain
            )
        );
        await _runner.ApplyAsync([Definition(_targetA, lenient)]);
        FakeConnector connector = await _connectors.NextAsync();

        DataPoint good = Point(1.0);
        DataPoint uncertain = Point(2.0) with { Quality = DataQuality.Uncertain };
        DataPoint bad = Point(3.0) with { Quality = DataQuality.Bad };
        DataPoint last = Point(4.0);
        connector.Push(good);
        connector.Push(uncertain);
        connector.Push(bad);
        connector.Push(last);

        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 2 && _publishers.PublishedTo(lenient) == 3);
        Assert.Equal([good, last], _publishers.For(_targetA).Published);
        Assert.Equal([good, uncertain, last], _publishers.For(lenient).Published);
    }

    [Fact]
    public async Task Apply_ForwardsRejectedValuesToATargetThatPublishesThem()
    {
        MqttDataTarget withRejectedTopic = MqttDataTarget.Create(
            "With rejected topic",
            MqttDataTargetConfiguration.Create(
                new Uri("mqtt://localhost"),
                [MqttTopicLevel.Literal("plant")],
                DataQuality.Good,
                [MqttTopicLevel.Literal("rejected")]
            )
        );
        await _runner.ApplyAsync([Definition(withRejectedTopic)]);
        FakeConnector connector = await _connectors.NextAsync();

        DataPoint bad = Point(1.0) with { Quality = DataQuality.Bad };
        connector.Push(bad);

        await WaitUntil(() => _publishers.PublishedTo(withRejectedTopic) == 1);
        Assert.Equal([bad], _publishers.For(withRejectedTopic).Published);
    }

    [Fact]
    public async Task Off_kind_starts_no_connector_and_reports_reason()
    {
        await _runner.ApplyAsync([Definition(_targetA) with { KindState = new(false, "Turned off by its plugin") }]);

        // Gives a wrongly started run the time to create its connector and publisher.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Null(_connectors.TryNext());
        Assert.Empty(_publishers.Created);
        Assert.Single(_runner.Running);
        Assert.Contains(
            _logger.Collector.GetSnapshot(),
            r => r.Level == LogLevel.Warning && r.Message.Contains("Turned off by its plugin", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Kind_turning_on_starts_source_without_edit()
    {
        await _runner.ApplyAsync([Definition(_targetA) with { KindState = new(false, "Turned off by its plugin") }]);
        await _runner.ApplyAsync([Definition(_targetA) with { KindState = new(false, "Turned off by its plugin") }]);
        Assert.Null(_connectors.TryNext());

        // Same source version: only the kind's state changed.
        await _runner.ApplyAsync([Definition(_targetA)]);
        await _runner.ApplyAsync([Definition(_targetA)]);

        FakeConnector connector = await _connectors.NextAsync();
        connector.Push(Point(1.0));
        await WaitUntil(() => _publishers.PublishedTo(_targetA) == 1);
        Assert.Null(_connectors.TryNext());
    }

    [Fact]
    public async Task Kind_turning_off_stops_running_source()
    {
        await _runner.ApplyAsync([Definition(_targetA)]);
        FakeConnector connector = await _connectors.NextAsync();
        await WaitUntil(() => _publishers.Created.Count == 1);

        await _runner.ApplyAsync([Definition(_targetA) with { KindState = new(false, "Plugin not installed") }]);

        Assert.True(connector.Disposed);
        Assert.True(_publishers.For(_targetA).Disposed);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Null(_connectors.TryNext());
        Assert.Single(_publishers.Created);
        Assert.False(Assert.Single(_runner.Running).KindState.IsOn);
    }

    [Fact]
    public async Task Off_kind_with_new_targets_still_publishes_nothing()
    {
        await _runner.ApplyAsync([Definition(_targetA) with { KindState = new(false, "Turned off by its plugin") }]);

        await _runner.ApplyAsync([Definition(_targetA, _targetB) with { KindState = new(false, "Turned off by its plugin") }]);

        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Empty(_publishers.Created);
        Assert.Null(_connectors.TryNext());
    }

    [Fact]
    public async Task Plugin_whose_state_throws_does_not_block_other_sources()
    {
        IDataSourceKindService broken = Substitute.For<IDataSourceKindService>();
        broken.State.Returns(_ => throw new InvalidOperationException("broken plugin"));
        await using ServiceProvider services = new ServiceCollection()
            .AddKeyedScoped("broken", (_, _) => broken)
            .BuildServiceProvider();
        IDataSourceKindAvailability availability = Substitute.For<IDataSourceKindAvailability>();
        availability.IsAvailable(Arg.Any<DataSourceKind>()).Returns(true);
        DataSourceKinds kinds = new(
            [new DataSourceKind("broken", "Broken", "icon", typeof(object), typeof(object))],
            services,
            availability,
            NullLogger<DataSourceKinds>.Instance
        );
        PluginDataSource plugin = PluginDataSource.Create("Press", "broken").Value;
        Route route = Route.Create("Route 1", [_source.Id, plugin.Id], [_targetA.Id]);

        // What a reload does with the loaded rows.
        IReadOnlyList<SourceDefinition> definitions = SourceDefinition.Group(
            [route],
            new Dictionary<DataSourceId, DataSource> { [_source.Id] = _source, [plugin.Id] = plugin },
            new Dictionary<DataTargetId, DataTarget> { [_targetA.Id] = _targetA },
            kinds.StateOf
        );
        await _runner.ApplyAsync(definitions);

        FakeConnector connector = await _connectors.NextAsync();
        Assert.Equal(_source.Id, connector.SourceId);
        Assert.Equal(
            DataSourceKinds.NotInstalled,
            Assert.Single(_runner.Running, d => d.Source.Id == plugin.Id).KindState
        );
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Null(_connectors.TryNext());
    }

    public async ValueTask DisposeAsync()
    {
        await _runner.ApplyAsync([]);
        await _services.DisposeAsync();
    }

    private SourceDefinition Definition(params DataTarget[] targets) => new(_source, targets, ["Route 1"], [_routeId]);

    private DataPoint Point(double value) =>
        new(
            _source.Id,
            _source.Name,
            DataSourceVariableId.New(),
            "Temperature",
            "ns=2;s=Temperature",
            value,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            DataQuality.Good
        );

    private static MqttDataTarget Target(string name) =>
        MqttDataTarget.Create(
            name,
            MqttDataTargetConfiguration.Create(new Uri("mqtt://localhost"), [MqttTopicLevel.Literal("plant")])
        );

    /// <summary>Sets <see cref="IAggregateRoot.Version"/>, which persistence normally owns.</summary>
    private static void SetVersion(IAggregateRoot aggregate, long version)
    {
        PropertyInfo property = aggregate.GetType().GetProperty(nameof(IAggregateRoot.Version))!;
        property.DeclaringType!.GetProperty(nameof(IAggregateRoot.Version))!.SetValue(aggregate, version);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(Timeout);

        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    private sealed class FakeConnectorFactory : IDataSourceConnectorFactory
    {
        private readonly Channel<FakeConnector> _created = Channel.CreateUnbounded<FakeConnector>();

        public bool CanCreate(DataSource source) => true;

        public IDataSourceConnector Create(DataSource source)
        {
            FakeConnector connector = new(source.Id);
            _created.Writer.TryWrite(connector);
            return connector;
        }

        /// <summary>The next connector the runner created, in order.</summary>
        public async Task<FakeConnector> NextAsync()
        {
            using CancellationTokenSource timeout = new(Timeout);
            return await _created.Reader.ReadAsync(timeout.Token);
        }

        /// <summary>The next connector the runner created, or <c>null</c> if it created none.</summary>
        public FakeConnector? TryNext() => _created.Reader.TryRead(out FakeConnector? connector) ? connector : null;
    }

    private sealed class FakeConnector(DataSourceId sourceId) : IDataSourceConnector
    {
        private readonly Channel<DataPoint> _points = Channel.CreateUnbounded<DataPoint>();

        public DataSourceId SourceId => sourceId;
        public bool IsConnected { get; private set; }
        public bool Disposed { get; private set; }

        public void Push(DataPoint point) => _points.Writer.TryWrite(point);

        public void EndStream() => _points.Writer.TryComplete();

        public Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
        {
            IsConnected = true;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<IReadOnlyList<DataPoint>>> ReadAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<DataPoint> SubscribeAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            await foreach (DataPoint point in _points.Reader.ReadAllAsync(cancellationToken))
            {
                yield return point;
            }
        }

        public Task<Result<DataSourceBrowseResult>> BrowseAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            IsConnected = false;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            IsConnected = false;
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakePublisherFactory : IDataTargetPublisherFactory
    {
        /// <summary>Results of the next connect attempts, of any publisher; success once empty.</summary>
        public ConcurrentQueue<Result> ConnectResults { get; } = new();

        public HashSet<DataTargetId> Unsupported { get; } = [];

        public ConcurrentQueue<FakePublisher> Created { get; } = new();

        public bool CanCreate(DataTarget target) => !Unsupported.Contains(target.Id);

        public IDataTargetPublisher Create(DataTarget target)
        {
            FakePublisher publisher = new(target.Id, this);
            Created.Enqueue(publisher);
            return publisher;
        }

        /// <summary>The latest publisher created for <paramref name="target"/>.</summary>
        public FakePublisher For(DataTarget target) => Created.Last(p => p.TargetId == target.Id);

        /// <summary>
        /// What the latest publisher for <paramref name="target"/> published; 0 while there is none. For waiting:
        /// the route creates its publishers concurrently with reading the source, so a data point can be pushed
        /// (and wait in the target's buffer) before the publisher exists.
        /// </summary>
        public int PublishedTo(DataTarget target) =>
            Created.LastOrDefault(p => p.TargetId == target.Id)?.Published.Count ?? 0;
    }

    private sealed class FakePublisher(DataTargetId targetId, FakePublisherFactory factory) : IDataTargetPublisher
    {
        private int _connectCalls;

        public DataTargetId TargetId => targetId;
        public bool IsConnected { get; private set; }
        public bool Disposed { get; private set; }
        public int ConnectCalls => Volatile.Read(ref _connectCalls);
        public ConcurrentQueue<DataPoint> Published { get; } = new();

        public Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _connectCalls);
            Result result = factory.ConnectResults.TryDequeue(out Result? next) ? next : Result.Success();
            IsConnected = result.IsSuccess;
            return Task.FromResult(result);
        }

        public Task<Result> PublishAsync(
            IReadOnlyCollection<DataPoint> dataPoints,
            CancellationToken cancellationToken = default
        )
        {
            foreach (DataPoint point in dataPoints)
            {
                Published.Enqueue(point);
            }

            return Task.FromResult(Result.Success());
        }

        public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            IsConnected = false;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            IsConnected = false;
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
