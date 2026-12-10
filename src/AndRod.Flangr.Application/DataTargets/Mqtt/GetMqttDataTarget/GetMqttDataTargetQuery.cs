using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataPoints;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.DataTargets.Mqtt;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.DataTargets.Mqtt.GetMqttDataTarget;

/// <summary>Gets an MQTT data target to edit it.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetMqttDataTargetQuery(DataTargetId Id) : IQuery<Result<MqttDataTargetDetails>>;

/// <summary>An MQTT data target as edited in its dialog.</summary>
/// <param name="Version">Send it back with the update, so a concurrent edit is detected.</param>
public sealed record MqttDataTargetDetails(
    DataTargetId Id,
    long Version,
    string Name,
    string BrokerUrl,
    IReadOnlyList<MqttTopicLevel> TopicLevels,
    DataQuality MinimumQuality,
    IReadOnlyList<MqttTopicLevel> RejectedTopicLevels
);
