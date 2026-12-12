using FluentValidation;

namespace AndRod.Flangr.Domain.DataSources.Plugin;

/// <summary>
/// The configuration of a <see cref="PluginDataSource"/>. It has no fields: the plugin keeps its own settings
/// in tables it owns, keyed by the id of this configuration.
/// </summary>
public sealed class PluginDataSourceConfiguration : DataSourceConfiguration
{
    private PluginDataSourceConfiguration() { } // EF

    private PluginDataSourceConfiguration(DataSourceConfigurationId id)
        : base(id) { }

    /// <summary>Creates a configuration with a new identity.</summary>
    public static PluginDataSourceConfiguration Create() => new(DataSourceConfigurationId.New());
}

internal sealed class PluginDataSourceConfigurationValidator : AbstractValidator<PluginDataSourceConfiguration>
{
    public PluginDataSourceConfigurationValidator(IValidator<DataSourceConfiguration> configurationValidator)
    {
        Include(configurationValidator);
    }
}
