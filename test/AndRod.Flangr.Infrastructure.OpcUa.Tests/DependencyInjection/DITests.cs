using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DependencyInjection;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Infrastructure.OpcUa.DependencyInjection;
using Ardalis.Result;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AndRod.Flangr.Infrastructure.OpcUa.Tests.DependencyInjection;

public class DITests
{
    [Fact]
    public async Task AddOpcUaInfrastructure_ProvidesConnectorForOpcUaDataSource()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddApplicationServices()
            .AddOpcUaInfrastructure()
            .BuildServiceProvider();
        OpcUaDataSource source = OpcUaDataSource.Create("Line 1");

        Result<IDataSourceConnector> result = provider.GetRequiredService<DataSourceConnectorProvider>().Create(source);

        Assert.True(result.IsSuccess);
        await using IDataSourceConnector connector = result.Value;
        Assert.IsType<OpcUaDataSourceConnector>(connector);
        Assert.Equal(source.Id, connector.SourceId);
    }

    [Fact]
    public async Task AddOpcUaInfrastructure_RegistersOneSharedClient()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddOpcUaInfrastructure()
            .BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<OpcUaClient>(), provider.GetRequiredService<OpcUaClient>());
        Assert.NotNull(provider.GetRequiredService<Opc.Ua.Client.IManagedSessionFactory>());
    }

    [Fact]
    public async Task AddOpcUaInfrastructure_AppliesConnectorSettings()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddOpcUaInfrastructure(configureConnector: o => o.LoginRetryDelay = TimeSpan.FromSeconds(30))
            .BuildServiceProvider();

        Assert.Equal(
            TimeSpan.FromSeconds(30),
            provider.GetRequiredService<IOptions<OpcUaConnectorOptions>>().Value.LoginRetryDelay
        );
    }

    [Fact]
    public async Task AddOpcUaInfrastructure_RejectsLoginRetryDelayThatIsNotPositive()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddOpcUaInfrastructure(configureConnector: o => o.LoginRetryDelay = TimeSpan.Zero)
            .BuildServiceProvider();

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<OpcUaConnectorOptions>>().Value
        );
        Assert.Contains("LoginRetryDelay", exception.Message);
    }
}
