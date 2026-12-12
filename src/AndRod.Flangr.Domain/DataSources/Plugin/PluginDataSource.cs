using AndRod.Flangr.Base.Domain.Entities;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation;
using FluentValidation.Results;

namespace AndRod.Flangr.Domain.DataSources.Plugin;

/// <summary>
/// A data source that a plugin implements, e.g. a PLC driver. The core only knows its name, which plugin owns it
/// and its variables; the plugin stores its own settings.
/// </summary>
public sealed class PluginDataSource : DataSource
{
    /// <summary>The longest <see cref="PluginType"/> allowed.</summary>
    public const int MaxPluginTypeLength = 100;

    private static readonly DataSourceValidator NameValidator = new(new InlineValidator<IAggregateRoot>());

    /// <summary>The key of the plugin that owns this source.</summary>
    public string PluginType { get; private set; }

    /// <summary>The configuration of this source; it holds no settings, see <see cref="PluginDataSourceConfiguration"/>.</summary>
    public new PluginDataSourceConfiguration Configuration => (PluginDataSourceConfiguration)base.Configuration;

    /// <summary>The variables of this source.</summary>
    public IEnumerable<PluginDataSourceVariable> PluginVariableEndpoints =>
        VariableEndpoints.OfType<PluginDataSourceVariable>();

#pragma warning disable CS8618 // EF Core sets PluginType during rehydration.
    private PluginDataSource() { } // EF
#pragma warning restore CS8618

    private PluginDataSource(string name, string pluginType)
        : base(name, PluginDataSourceConfiguration.Create())
    {
        PluginType = pluginType;
    }

    /// <summary>Adds a variable. Does nothing, and returns <c>false</c>, if its path is already present.</summary>
    public bool AddVariableEndpoint(PluginDataSourceVariable variableEndpoint) =>
        base.AddVariableEndpoint(variableEndpoint);

    /// <summary>Removes a variable. Returns <c>false</c> if the source did not contain it.</summary>
    public bool RemoveVariableEndpoint(PluginDataSourceVariable variableEndpoint) =>
        base.RemoveVariableEndpoint(variableEndpoint);

    /// <summary>Gives the source a new name if it follows the data source name rules. Uniqueness is checked elsewhere.</summary>
    public new Result Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        Result check = CheckName(new PluginDataSource(name, PluginType));
        if (!check.IsSuccess)
        {
            return check;
        }

        base.Rename(name);
        return Result.Success();
    }

    /// <summary>
    /// Counts a change that only touched the plugin's own settings, so the version still moves and
    /// a run of this source restarts.
    /// </summary>
    public void Touch() => BumpVersion();

    /// <summary>Creates a source of the given plugin.</summary>
    public static Result<PluginDataSource> Create(string name, string pluginType)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(pluginType);

        if (string.IsNullOrWhiteSpace(pluginType))
        {
            return Result<PluginDataSource>.Invalid(new ValidationError(nameof(PluginType), "Plugin type is required."));
        }

        if (pluginType.Length > MaxPluginTypeLength)
        {
            return Result<PluginDataSource>.Invalid(
                new ValidationError(nameof(PluginType), $"Plugin type must not exceed {MaxPluginTypeLength} characters.")
            );
        }

        var source = new PluginDataSource(name, pluginType);

        Result check = CheckName(source);
        return check.IsSuccess ? Result.Success(source) : Result<PluginDataSource>.Invalid(check.ValidationErrors);
    }

    // Only the name rules; the probe is a throw-away source that carries the name to the shared validator.
    private static Result CheckName(DataSource probe)
    {
        ValidationResult validation = NameValidator.Validate(probe, options => options.IncludeProperties(x => x.Name));

        return validation.IsValid ? Result.Success() : Result.Invalid(validation.AsErrors());
    }
}
