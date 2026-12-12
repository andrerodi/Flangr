using AndRod.Flangr.Application.DataPoints;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Browsing;
using Ardalis.Result;
using NSubstitute;

namespace AndRod.Flangr.Web.Tests.Browsing;

public sealed class DataSourceAddressSpaceTests
{
    private static CurrentUser UserWith(Role role) =>
        new("u1", "user", "User", SignInMethod.Local, role);

    [Fact]
    public void ForOpcUa_AsViewer_IsForbidden_AndNoConnectorIsCreated()
    {
        IDataSourceConnectorFactory factory = Substitute.For<IDataSourceConnectorFactory>();
        DataSourceConnectorProvider provider = new([factory]);

        Result<DataSourceAddressSpace> result = DataSourceAddressSpace.ForOpcUa(
            provider,
            OpcUaDataSourceConfiguration.Create(),
            UserWith(Role.Viewer)
        );

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Empty(factory.ReceivedCalls());
        Assert.Equal(
            ResultStatus.Forbidden,
            DataSourceAddressSpace.ForOpcUa(provider, OpcUaDataSourceConfiguration.Create(), null).Status
        );
    }

    [Fact]
    public async Task ForOpcUa_AsEngineer_Succeeds()
    {
        DataSourceConnectorProvider provider = new([Substitute.For<IDataSourceConnectorFactory>()]);

        Result<DataSourceAddressSpace> result = DataSourceAddressSpace.ForOpcUa(
            provider,
            OpcUaDataSourceConfiguration.Create(),
            UserWith(Role.Engineer)
        );

        Assert.True(result.IsSuccess);
        await result.Value.DisposeAsync();
    }

    private static IDataSourceKindService KindService(DataSourceKindState state, out IDataSourceConnector connector)
    {
        connector = Substitute.For<IDataSourceConnector>();
        connector.IsConnected.Returns(true);
        connector.ConnectAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        connector
            .BrowseAsync(Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new DataSourceBrowseResult([new("a", "a", DataSourceNodeKind.Variable, "Int32", true, [])], false)
                )
            );

        IDataSourceKindService kind = Substitute.For<IDataSourceKindService>();
        kind.State.Returns(state);
        kind.CreateConnector(Arg.Any<object>(), Arg.Any<IReadOnlyList<DataSourceVariable>>())
            .Returns(Result.Success(connector));
        return kind;
    }

    [Fact]
    public async Task Plugin_browse_lists_test_node_a()
    {
        IDataSourceKindService kind = KindService(DataSourceKindState.On, out _);
        kind.Endpoint(Arg.Any<object>()).Returns("test://host");

        Result<DataSourceAddressSpace> result = DataSourceAddressSpace.ForPlugin(
            kind,
            new object(),
            UserWith(Role.Engineer)
        );

        Assert.True(result.IsSuccess);
        await using DataSourceAddressSpace space = result.Value;
        Assert.Equal("test://host", space.Endpoint);

        Result<AddressSpaceSnapshot> browsed = await space.BrowseAsync(TestContext.Current.CancellationToken);

        Assert.True(browsed.IsSuccess);
        Assert.Equal("a", Assert.Single(browsed.Value.Result.Nodes).Path);
        kind.Received(1).CreateConnector(Arg.Any<object>(), Arg.Is<IReadOnlyList<DataSourceVariable>>(v => v.Count == 0));
    }

    [Fact]
    public async Task Plugin_read_creates_connector_with_the_node_as_only_variable()
    {
        IDataSourceKindService kind = KindService(DataSourceKindState.On, out IDataSourceConnector connector);
        kind.DefaultVariableName(Arg.Any<DataSourceNode>()).Returns("Node A");
        connector.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<DataPoint>>.Success([]));
        await using DataSourceAddressSpace space = DataSourceAddressSpace
            .ForPlugin(kind, new object(), UserWith(Role.Engineer))
            .Value;

        await space.ReadAsync(
            new DataSourceNode("a", "a", DataSourceNodeKind.Variable, "Int32", true, []),
            TestContext.Current.CancellationToken
        );

        kind.Received(1)
            .CreateConnector(
                Arg.Any<object>(),
                Arg.Is<IReadOnlyList<DataSourceVariable>>(v =>
                    v.Count == 1 && v[0] is PluginDataSourceVariable && v[0].Path == "a" && v[0].Name == "Node A"
                )
            );
    }

    [Fact]
    public void Plugin_browse_forbidden_for_viewer()
    {
        IDataSourceKindService kind = KindService(DataSourceKindState.On, out _);

        Assert.Equal(
            ResultStatus.Forbidden,
            DataSourceAddressSpace.ForPlugin(kind, new object(), UserWith(Role.Viewer)).Status
        );
        Assert.Equal(ResultStatus.Forbidden, DataSourceAddressSpace.ForPlugin(kind, new object(), null).Status);
        kind.DidNotReceive().CreateConnector(Arg.Any<object>(), Arg.Any<IReadOnlyList<DataSourceVariable>>());
    }

    [Fact]
    public void Plugin_browse_when_off_is_invalid_with_reason()
    {
        IDataSourceKindService kind = KindService(new DataSourceKindState(false, "Turned off by its plugin"), out _);

        Result<DataSourceAddressSpace> result = DataSourceAddressSpace.ForPlugin(
            kind,
            new object(),
            UserWith(Role.Engineer)
        );

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == "Turned off by its plugin");
    }
}
