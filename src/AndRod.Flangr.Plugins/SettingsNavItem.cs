using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Plugins;

/// <summary>
/// An item of the Settings menu, shown to Admins after the gateway's own sign-in settings. The page it links to is a
/// routed component of the plugin; it guards itself, e.g. with <c>[Authorize(Policy = "Admin")]</c>.
/// </summary>
/// <param name="Title">The text of the item.</param>
/// <param name="Href">The page's route without the leading slash, e.g. <c>settings/my-plugin</c>.</param>
/// <param name="Icon">An SVG icon such as <c>Icons.Material.Filled.Extension</c> of MudBlazor.</param>
public sealed record SettingsNavItem(string Title, string Href, string Icon);

public static class SettingsNavItemServiceCollectionExtensions
{
    /// <summary>Adds an item to the Settings menu.</summary>
    public static IServiceCollection AddSettingsNavItem(
        this IServiceCollection services,
        string title,
        string href,
        string icon
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddSingleton(new SettingsNavItem(title, href, icon));
    }
}
