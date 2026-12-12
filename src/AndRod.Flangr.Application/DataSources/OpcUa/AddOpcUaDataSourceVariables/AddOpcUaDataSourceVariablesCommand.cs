using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.OpcUa.AddOpcUaDataSourceVariables;

/// <summary>
/// Adds variables to an OPC UA data source. Paths it already has are skipped.
/// </summary>
/// <param name="Variables">The variables to add.</param>
/// <returns>How many variables were added.</returns>
[RequiresRole(Role.Engineer)]
public sealed record AddOpcUaDataSourceVariablesCommand(
    DataSourceId Id,
    IReadOnlyCollection<NewDataSourceVariable> Variables
) : ICommand<Result<int>>;

internal sealed class AddOpcUaDataSourceVariablesCommandValidator
    : AbstractValidator<AddOpcUaDataSourceVariablesCommand>
{
    public AddOpcUaDataSourceVariablesCommandValidator()
    {
        RuleFor(x => x.Variables).NotEmpty().WithMessage("Select at least one variable.");
        RuleForEach(x => x.Variables)
            .Must(v => v is not null && !string.IsNullOrWhiteSpace(v.Path))
            .WithMessage("A variable path must not be empty.");
    }
}
