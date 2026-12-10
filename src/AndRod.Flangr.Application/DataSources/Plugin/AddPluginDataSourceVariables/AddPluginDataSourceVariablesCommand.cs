using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.Plugin.AddPluginDataSourceVariables;

/// <summary>
/// Adds variables to a plugin data source. Paths it already has are skipped. Each variable is validated (path 3 to
/// 200 characters, name at most 200); then the plugin checks them
/// (<see cref="IDataSourceKindService.CheckVariablesAsync"/>) and may refuse them. Refused, too, while the kind is off
/// or its plugin is missing. Whenever it is refused, nothing is added.
/// </summary>
/// <param name="Variables">The variables to add; the path is the plugin's node path.</param>
/// <returns>Success; a warning of the plugin, e.g. that the device could not be asked, is the success message.</returns>
[RequiresRole(Role.Engineer)]
public sealed record AddPluginDataSourceVariablesCommand(
    DataSourceId Id,
    IReadOnlyCollection<NewDataSourceVariable> Variables
) : ICommand<Result>;

internal sealed class AddPluginDataSourceVariablesCommandValidator
    : AbstractValidator<AddPluginDataSourceVariablesCommand>
{
    public AddPluginDataSourceVariablesCommandValidator()
    {
        RuleFor(x => x.Variables).NotEmpty().WithMessage("Select at least one variable.");
        RuleForEach(x => x.Variables)
            .Must(v => v is not null && !string.IsNullOrWhiteSpace(v.Path))
            .WithMessage("A variable path must not be empty.");
    }
}
