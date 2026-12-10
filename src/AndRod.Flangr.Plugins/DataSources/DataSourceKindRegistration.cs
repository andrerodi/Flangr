using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AndRod.Flangr.Plugins.DataSources;

public static class DataSourceKindServiceCollectionExtensions
{
    /// <summary>
    /// Adds a data source kind: its <see cref="DataSourceKind"/> and its scoped <typeparamref name="TService"/>,
    /// which the core finds by <paramref name="pluginType"/> through <see cref="DataSourceKinds"/>.
    /// </summary>
    /// <param name="pluginType">The stable key stored in each source of the kind, at most 100 characters.</param>
    /// <param name="displayName">The name shown to users.</param>
    /// <param name="icon">An SVG icon such as <c>Icons.Material.Filled.Memory</c> of MudBlazor.</param>
    /// <exception cref="ArgumentException">The key is empty, too long or already registered.</exception>
    public static IServiceCollection AddDataSourceKind<TForm, TSettings, TService>(
        this IServiceCollection services,
        string pluginType,
        string displayName,
        string icon
    )
        where TForm : DataSourceSettingsForm<TSettings>
        where TService : class, IDataSourceKindService
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginType);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(icon);
        if (pluginType.Length > PluginDataSource.MaxPluginTypeLength)
        {
            throw new ArgumentException(
                $"Plugin type must not exceed {PluginDataSource.MaxPluginTypeLength} characters.",
                nameof(pluginType)
            );
        }

        // Keyed descriptors throw on ImplementationInstance.
        if (
            services.Any(d =>
                !d.IsKeyedService && d.ImplementationInstance is DataSourceKind k && k.PluginType == pluginType
            )
        )
        {
            throw new ArgumentException($"Data source kind '{pluginType}' is already registered.", nameof(pluginType));
        }

        services.AddSingleton(new DataSourceKind(pluginType, displayName, icon, typeof(TForm), typeof(TSettings)));
        services.TryAddScoped<TService>();
        services.AddKeyedScoped<IDataSourceKindService>(pluginType, (sp, _) => sp.GetRequiredService<TService>());
        return services;
    }
}
