using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.Plugin.CreatePluginDataSource;

/// <summary>Adds a data source of a plugin's kind. The settings are saved by the plugin, in the same transaction.</summary>
/// <param name="PluginType">The kind, see <see cref="DataSourceKind.PluginType"/>.</param>
/// <param name="Settings">The kind's own settings, an instance of <see cref="DataSourceKind.SettingsType"/>.</param>
[RequiresRole(Role.Engineer)]
public sealed record CreatePluginDataSourceCommand(string PluginType, string Name, object Settings)
    : ICommand<Result<DataSourceId>>
{
    // The settings may hold secrets.
    public override string ToString() => $"{nameof(CreatePluginDataSourceCommand)} {{ PluginType = {PluginType}, Name = {Name} }}";
}

internal sealed class CreatePluginDataSourceCommandValidator : AbstractValidator<CreatePluginDataSourceCommand>
{
    public CreatePluginDataSourceCommandValidator()
    {
        RuleFor(x => x.PluginType).NotEmpty().WithMessage("Plugin type is required.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(x => x.Settings).NotNull().WithMessage("Settings are required.");
    }
}
