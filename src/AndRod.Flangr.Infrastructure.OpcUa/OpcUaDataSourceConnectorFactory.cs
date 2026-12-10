using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Infrastructure.OpcUa;

/// <summary>
/// Creates connectors that all share the sessions of the one <see cref="OpcUaClient"/>.
/// </summary>
internal sealed class OpcUaDataSourceConnectorFactory(
    OpcUaClient client,
    OpcUaMetrics metrics,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory
) : IDataSourceConnectorFactory
{
    public bool CanCreate(DataSource source) => source is OpcUaDataSource;

    public IDataSourceConnector Create(DataSource source)
    {
        if (source is not OpcUaDataSource opcUaSource)
        {
            throw new ArgumentException(
                $"Expected an {nameof(OpcUaDataSource)}, got '{source?.GetType().Name}'.",
                nameof(source)
            );
        }

        return new OpcUaDataSourceConnector(
            client,
            opcUaSource,
            metrics,
            timeProvider,
            loggerFactory.CreateLogger<OpcUaDataSourceConnector>()
        );
    }
}
