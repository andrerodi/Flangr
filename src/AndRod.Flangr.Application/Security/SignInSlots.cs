using System.Security.Claims;
using Ardalis.Result;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// Keeps one sign-in method or session check that cannot be created (a plugin's, say, missing a dependency) from
/// taking the others down: the container creates a list of them all at once, so a single failure would fail the
/// whole list, and with it every plugin session and the sign-in page.
/// </summary>
public static class SignInSlots
{
    private const string LogCategory = "AndRod.Flangr.Application.Security.SignInSlots";

    /// <summary>
    /// Wraps every <see cref="IPasswordSignInMethod"/> and <see cref="ISessionCheck"/> registered so far: one that
    /// cannot be created is logged and left out (a method that knows no user; a check that applies to no session).
    /// Call it once, after the core and the plugins registered theirs.
    /// </summary>
    /// <param name="services">The services the core and the plugins registered.</param>
    /// <param name="isSwitchedOff">
    /// Asked with the original registration whenever one is created; true leaves it out as well, e.g. for a plugin
    /// that failed to start. A singleton is asked once, when it is first needed.
    /// </param>
    public static IServiceCollection IsolateSignInSlotFailures(
        this IServiceCollection services,
        Func<ServiceDescriptor, bool>? isSwitchedOff = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        Isolate<IPasswordSignInMethod>(services, new LeftOutPasswordSignIn(), isSwitchedOff);
        Isolate<ISessionCheck>(services, new LeftOutSessionCheck(), isSwitchedOff);
        return services;
    }

    private static void Isolate<T>(IServiceCollection services, T leftOut, Func<ServiceDescriptor, bool>? isSwitchedOff)
        where T : class
    {
        for (int i = 0; i < services.Count; i++)
        {
            ServiceDescriptor original = services[i];
            // Keyed ones are not part of the list. A ready instance cannot fail to be created, so it is only wrapped
            // when it may be switched off.
            if (
                original.ServiceType != typeof(T)
                || original.IsKeyedService
                || (original.ImplementationInstance is not null && isSwitchedOff is null)
            )
            {
                continue;
            }

            services[i] = new ServiceDescriptor(
                typeof(T),
                sp => Create(sp, original, leftOut, isSwitchedOff),
                original.Lifetime
            );
        }
    }

    private static T Create<T>(
        IServiceProvider services,
        ServiceDescriptor original,
        T leftOut,
        Func<ServiceDescriptor, bool>? isSwitchedOff
    )
        where T : class
    {
        try
        {
            if (isSwitchedOff?.Invoke(original) == true)
            {
                return leftOut;
            }

            return (T)(
                original.ImplementationInstance
                ?? (
                    original.ImplementationFactory is { } factory
                        ? factory(services)
                        : ActivatorUtilities.CreateInstance(services, original.ImplementationType!)
                )
            );
        }
        catch (Exception ex)
        {
            services
                .GetService<ILoggerFactory>()
                ?.CreateLogger(LogCategory)
                .LogError(
                    ex,
                    "The {Slot} {Implementation} could not be created and is left out.",
                    typeof(T).Name,
                    original.ImplementationType?.FullName ?? "registered by a factory"
                );
            return leftOut;
        }
    }

    private sealed class LeftOutPasswordSignIn : IPasswordSignInMethod
    {
        public Task<Result<AuthenticatedUser>> SignInAsync(string userName, string password, CancellationToken ct) =>
            Task.FromResult<Result<AuthenticatedUser>>(Result.Unauthorized());
    }

    // System is never a session's method (SessionClaims refuses it), so this check applies to no session.
    private sealed class LeftOutSessionCheck : ISessionCheck
    {
        public SignInMethod Method => SignInMethod.System;

        public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
            ValueTask.FromResult(false);
    }
}
