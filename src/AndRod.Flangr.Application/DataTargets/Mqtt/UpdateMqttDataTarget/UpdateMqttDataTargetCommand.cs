using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataPoints;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.DataTargets.Mqtt;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataTargets.Mqtt.UpdateMqttDataTarget;

/// <summary>Changes the name, broker, topics and minimum quality of an MQTT data target.</summary>
/// <param name="Version">The version the edit is based on, see <c>MqttDataTargetDetails.Version</c>.</param>
[RequiresRole(Role.Engineer)]
public sealed record UpdateMqttDataTargetCommand(
    DataTargetId Id,
    long Version,
    string Name,
    string BrokerUrl,
    IReadOnlyList<MqttTopicLevel> TopicLevels,
    DataQuality MinimumQuality = DataQuality.Good,
    IReadOnlyList<MqttTopicLevel>? RejectedTopicLevels = null
) : ICommand<Result>;

internal sealed class UpdateMqttDataTargetCommandValidator : AbstractValidator<UpdateMqttDataTargetCommand>
{
    public UpdateMqttDataTargetCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(x => x.BrokerUrl).MustBeBrokerUrl(MqttDataTargetConfiguration.UriSchemes);
        RuleFor(x => x.TopicLevels).NotNull().WithMessage("Topic must have at least one level.");
        RuleFor(x => x.MinimumQuality).IsInEnum().WithMessage("Minimum quality '{PropertyValue}' is unknown.");
    }
}
