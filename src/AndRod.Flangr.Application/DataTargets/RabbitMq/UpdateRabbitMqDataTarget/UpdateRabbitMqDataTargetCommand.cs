using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.DataTargets.RabbitMq;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataTargets.RabbitMq.UpdateRabbitMqDataTarget;

/// <summary>Changes the name, broker and routing of a RabbitMQ data target.</summary>
/// <param name="Version">The version the edit is based on, see <c>RabbitMqDataTargetDetails.Version</c>.</param>
[RequiresRole(Role.Engineer)]
public sealed record UpdateRabbitMqDataTargetCommand(
    DataTargetId Id,
    long Version,
    string Name,
    string BrokerUrl,
    string? Exchange,
    string RoutingKey
) : ICommand<Result>;

internal sealed class UpdateRabbitMqDataTargetCommandValidator : AbstractValidator<UpdateRabbitMqDataTargetCommand>
{
    public UpdateRabbitMqDataTargetCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(x => x.BrokerUrl).MustBeBrokerUrl(RabbitMqDataTargetConfiguration.UriSchemes);
        RuleFor(x => x.RoutingKey).NotEmpty().WithMessage("Routing key is required.");
    }
}
