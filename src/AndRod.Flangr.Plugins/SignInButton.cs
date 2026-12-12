using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Plugins;

/// <summary>
/// A button below the password form of the sign-in page, such as "Sign in with ...". <paramref name="Component"/>
/// takes <c>[Parameter] public string ReturnUrl { get; set; }</c>, the local URL to go to after the sign-in.
/// The page is rendered statically, so the component gets no interactivity.
/// </summary>
/// <param name="IsShown">Asked once for every request of the sign-in page.</param>
public sealed record SignInButton(Type Component, Func<IServiceProvider, bool> IsShown);

public static class SignInButtonServiceCollectionExtensions
{
    /// <summary>Adds a sign-in button; shown always, unless <paramref name="isShown"/> says otherwise.</summary>
    public static IServiceCollection AddSignInButton<TComponent>(
        this IServiceCollection services,
        Func<IServiceProvider, bool>? isShown = null
    )
        where TComponent : IComponent
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddSingleton(new SignInButton(typeof(TComponent), isShown ?? (_ => true)));
    }
}
