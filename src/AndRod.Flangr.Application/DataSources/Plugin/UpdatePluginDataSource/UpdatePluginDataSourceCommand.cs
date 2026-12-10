using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using FluentValidation;
using Mediator;

namespace AndRod.Flangr.Application.DataSources.Plugin.UpdatePluginDataSource;

/// <summary>Changes the name and settings of a plugin data source. Its variables stay.</summary>
/// <param name="Version">The version the edit is based on, see <c>PluginDataSourceDetails.Version</c>.</param>
/// <param name="Settings">The kind's own settings, an instance of <see cref="DataSourceKind.SettingsType"/>.</param>
/// <remarks>A warning of the plugin about the saved settings comes back as the success message.</remarks>
[RequiresRole(Role.Engineer)]
public sealed record UpdatePluginDataSourceCommand(DataSourceId Id, long Version, string Name, object Settings)
    : ICommand<Result>
{
    // The settings may hold secrets.
    public override string ToString() =>
        $"{nameof(UpdatePluginDataSourceCommand)} {{ Id = {Id}, Version = {Version}, Name = {Name} }}";
}

internal sealed class UpdatePluginDataSourceCommandValidator : AbstractValidator<UpdatePluginDataSourceCommand>
{
    public UpdatePluginDataSourceCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(x => x.Settings).NotNull().WithMessage("Settings are required.");
    }
}
