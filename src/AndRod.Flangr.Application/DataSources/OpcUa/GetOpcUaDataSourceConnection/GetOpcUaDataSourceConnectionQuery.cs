using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.OpcUa.GetOpcUaDataSourceConnection;

/// <summary>
/// Gets the connection settings of an OPC UA data source, to connect to its server, e.g. to browse it.
/// </summary>
/// <remarks>The result includes the password: use it to connect only, never send it to a client.</remarks>
[RequiresRole(Role.Engineer)]
public sealed record GetOpcUaDataSourceConnectionQuery(DataSourceId Id) : IQuery<Result<OpcUaDataSourceConfiguration>>;
