using FluentValidation;

namespace AndRod.Flangr.Domain.DataSources.Plugin;

/// <summary>A variable of a <see cref="PluginDataSource"/>. Its path is the plugin's node path.</summary>
public sealed class PluginDataSourceVariable : DataSourceVariable
{
    private PluginDataSourceVariable() { } // EF

    private PluginDataSourceVariable(string address, string name)
        : base(address, name) { }

    /// <param name="address">The plugin's node path of the variable.</param>
    /// <param name="name">The human readable name.</param>
    public static PluginDataSourceVariable Create(string address, string name)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(name);

        return new PluginDataSourceVariable(address, name.Trim());
    }
}

internal sealed class PluginDataSourceVariableValidator : AbstractValidator<PluginDataSourceVariable>
{
    public PluginDataSourceVariableValidator(IValidator<DataSourceVariable> variableValidator)
    {
        Include(variableValidator);
    }
}
