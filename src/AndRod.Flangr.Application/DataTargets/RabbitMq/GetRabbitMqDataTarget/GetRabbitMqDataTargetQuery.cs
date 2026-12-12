using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataTargets.RabbitMq.GetRabbitMqDataTarget;

/// <summary>Gets a RabbitMQ data target to edit it.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetRabbitMqDataTargetQuery(DataTargetId Id) : IQuery<Result<RabbitMqDataTargetDetails>>;

/// <summary>A RabbitMQ data target as edited in its dialog.</summary>
/// <param name="Version">Send it back with the update, so a concurrent edit is detected.</param>
public sealed record RabbitMqDataTargetDetails(
    DataTargetId Id,
    long Version,
    string Name,
    string BrokerUrl,
    string Exchange,
    string RoutingKey
);
