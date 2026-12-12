using AndRod.Flangr.Domain.DataSources;

namespace AndRod.Flangr.Application.DataSources;

/// <summary>
/// Creates <see cref="IDataSourceConnector"/>s for one kind of <see cref="DataSource"/>.
/// Each protocol project registers one; <see cref="DataSourceConnectorProvider"/> picks the matching one.
/// </summary>
public interface IDataSourceConnectorFactory
{
    /// <summary>Whether this factory can create a connector for <paramref name="source"/>.</summary>
    bool CanCreate(DataSource source);

    /// <summary>Creates a new, not yet connected connector for <paramref name="source"/>.</summary>
    /// <remarks>
    /// A source that is set up wrong, e.g. a plugin source without its settings, should still get a connector
    /// that reports the problem on connect. Should a factory throw anyway, <see cref="DataSourceConnectorProvider"/>
    /// turns the exception into an error result.
    /// </remarks>
    /// <exception cref="ArgumentException"><see cref="CanCreate"/> returns <c>false</c> for <paramref name="source"/>.</exception>
    IDataSourceConnector Create(DataSource source);
}
