using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AndRod.Flangr.Application.Tests.DataSources.Plugin;

public sealed class DataSourceKindsTests : IDisposable
{
    private const string TYPE = "example";

    private readonly IDataSourceKindService _service = Substitute.For<IDataSourceKindService>();
    private readonly ServiceProvider _services;
    private readonly DataSourceKinds _kinds;

    public DataSourceKindsTests()
    {
        _services = new ServiceCollection().AddKeyedScoped(TYPE, (_, _) => _service).BuildServiceProvider();
        IDataSourceKindAvailability availability = Substitute.For<IDataSourceKindAvailability>();
        availability.IsAvailable(Arg.Any<DataSourceKind>()).Returns(true);
        _kinds = new DataSourceKinds(
            [new DataSourceKind(TYPE, "Example", "icon", typeof(object), typeof(object))],
            _services,
            availability,
            NullLogger<DataSourceKinds>.Instance
        );
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public void StateOf_core_source_is_on()
    {
        Assert.Equal(DataSourceKindState.On, _kinds.StateOf(OpcUaDataSource.Create("Line 1")));
    }

    [Fact]
    public void StateOf_plugin_source_is_its_kinds_state()
    {
        _service.State.Returns(new DataSourceKindState(false, "Renew your license"));

        Assert.Equal(new DataSourceKindState(false, "Renew your license"), _kinds.StateOf(Plugin(TYPE)));
    }

    [Fact]
    public void StateOf_plugin_source_of_off_kind_without_reason_is_license_required()
    {
        _service.State.Returns(new DataSourceKindState(false, null));

        Assert.Equal(new DataSourceKindState(false, "License required"), _kinds.StateOf(Plugin(TYPE)));
    }

    [Fact]
    public void StateOf_plugin_source_of_unknown_kind_is_not_installed()
    {
        Assert.Equal(DataSourceKinds.NotInstalled, _kinds.StateOf(Plugin("unknown")));
    }

    [Fact]
    public void StateOf_plugin_source_whose_state_throws_is_not_installed()
    {
        _service.State.Returns(_ => throw new InvalidOperationException("broken plugin"));

        Assert.Equal(DataSourceKinds.NotInstalled, _kinds.StateOf(Plugin(TYPE)));
        Assert.Equal(DataSourceKinds.NotInstalled, _kinds.StateOf(TYPE));
    }

    [Fact]
    public void StateOf_an_on_kind_with_a_reason_is_plain_on()
    {
        _service.State.Returns(new DataSourceKindState(true, "Trial, 3 days left"));

        Assert.Equal(DataSourceKindState.On, _kinds.StateOf(Plugin(TYPE)));
        Assert.Equal(DataSourceKindState.On, _kinds.StateOf(TYPE));
    }

    [Fact]
    public void StateOf_kind_off_without_reason_is_license_required()
    {
        _service.State.Returns(new DataSourceKindState(false, null));

        Assert.Equal(new DataSourceKindState(false, "License required"), _kinds.StateOf(TYPE));
    }

    private static DataSource Plugin(string pluginType) => PluginDataSource.Create("Press", pluginType).Value;
}
