using AndRod.Flangr.Application.DataTargets;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.DataTargets.Mqtt;
using Microsoft.Extensions.Logging;
using MQTTnet;

namespace AndRod.Flangr.Infrastructure.Mqtt;

internal sealed class MqttDataTargetPublisherFactory(
    MqttMetrics metrics,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory
) : IDataTargetPublisherFactory
{
    private readonly MqttClientFactory _clientFactory = new();

    public bool CanCreate(DataTarget target) => target is MqttDataTarget;

    public IDataTargetPublisher Create(DataTarget target)
    {
        if (target is not MqttDataTarget mqttTarget)
        {
            throw new ArgumentException(
                $"Expected a {nameof(MqttDataTarget)}, got '{target?.GetType().Name}'.",
                nameof(target)
            );
        }

        return new MqttDataTargetPublisher(
            mqttTarget,
            _clientFactory.CreateMqttClient(),
            metrics,
            timeProvider,
            loggerFactory.CreateLogger<MqttDataTargetPublisher>()
        );
    }
}
