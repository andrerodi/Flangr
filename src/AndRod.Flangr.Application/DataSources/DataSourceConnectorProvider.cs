using AndRod.Flangr.Domain.DataSources;
using Ardalis.Result;

namespace AndRod.Flangr.Application.DataSources;

/// <summary>
/// Creates the <see cref="IDataSourceConnector"/> for any <see cref="DataSource"/> by picking the
/// registered <see cref="IDataSourceConnectorFactory"/> that supports it.
/// </summary>
public sealed class DataSourceConnectorProvider(IEnumerable<IDataSourceConnectorFactory> factories)
{
    private readonly IReadOnlyList<IDataSourceConnectorFactory> _factories = [.. factories];

    /// <summary>
    /// Creates a new <see cref="IDataSourceConnector"/> for the given <paramref name="source"/>.
    /// The connector is not yet connected to the data source.
    /// </summary>
    /// <returns>
    /// A new, not yet connected connector, or <see cref="ResultStatus.Error"/> if no registered factory
    /// supports the type of <paramref name="source"/> or the factory throws, e.g. a plugin whose settings for the
    /// source are missing. A factory that throws never reaches the caller, so one broken source cannot stop the
    /// health checks or runs of the others. A cancellation is not caught.
    /// </returns>
    public Result<IDataSourceConnector> Create(DataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        IDataSourceConnectorFactory? factory = _factories.FirstOrDefault(f => f.CanCreate(source));

        if (factory is null)
        {
            return Result.Error($"No connector is registered for data sources of type '{source.GetType().Name}'.");
        }

        try
        {
            return Result.Success(factory.Create(source));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Error($"No connector could be created for data source '{source.Name}': {ex.Message}");
        }
    }
}
