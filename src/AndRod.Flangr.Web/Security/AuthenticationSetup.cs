using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AndRod.Flangr.Web.Security;

public static class AuthenticationSetup
{
    public const string COOKIE_NAME = "flangr.auth";

    /// <summary>
    /// The lifetime of the cookie ticket. Only a bound for the ticket itself; the session limits of the sign-in
    /// settings do the real work. A signed-out session is remembered this long (see <see cref="SessionActivity"/>).
    /// </summary>
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(14);

    /// <summary>
    /// Cookie sign-in, the role policies and the sign-in throttle. Every endpoint needs a signed-in user unless it
    /// says <c>[AllowAnonymous]</c>.
    /// </summary>
    public static IServiceCollection AddAppAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = COOKIE_NAME;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.LoginPath = "/signin";
                options.AccessDeniedPath = "/access-denied";
                options.ExpireTimeSpan = CookieLifetime;
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = ValidateSessionAsync;
            });

        services
            .AddAuthorizationBuilder()
            .AddPolicy(nameof(Role.Viewer), p => p.RequireAssertion(c => AtLeast(c.User, Role.Viewer)))
            .AddPolicy(nameof(Role.Engineer), p => p.RequireAssertion(c => AtLeast(c.User, Role.Engineer)))
            .AddPolicy(nameof(Role.Admin), p => p.RequireAssertion(c => AtLeast(c.User, Role.Admin)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddCascadingAuthenticationState();
        services.AddSingleton<SignInThrottle>();
        services.AddSingleton<SessionActivity>();
        services.AddSingleton<ISessionStarter, SessionStarter>();
        services.AddSingleton<SessionValidator>();
        services.AddScoped<AuthenticationStateProvider, SessionRevalidationProvider>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    // Checks the session before it counts the request as activity: the other way round, a request after a long
    // pause would renew the session it should have ended.
    private static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
    {
        SessionValidator validator = context.HttpContext.RequestServices.GetRequiredService<SessionValidator>();
        if (context.Principal is { } principal && await validator.IsValidAsync(principal, context.HttpContext.RequestAborted))
        {
            // Circuit traffic (the long-polling fallback of SignalR included) is not the user doing something.
            if (!context.HttpContext.Request.Path.StartsWithSegments("/_blazor"))
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<SessionActivity>()
                    .Touch(principal.FindFirstValue(SessionClaims.SESSION_ID)!);
            }

            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    // Deleting the cookie only signs out this browser; revoking the session also ends every other copy of it.
    private static void RevokeSession(HttpContext context)
    {
        if (context.User.FindFirstValue(SessionClaims.SESSION_ID) is { } sid)
        {
            context.RequestServices.GetRequiredService<SessionActivity>().Revoke(sid);
        }
    }

    private static bool AtLeast(ClaimsPrincipal user, Role role) =>
        SessionClaims.ToCurrentUser(user)?.IsAtLeast(role) == true;

    /// <summary>The sign-out endpoints. The password sign-in itself is the <c>/signin</c> page.</summary>
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        // Anonymous so that a signed-out user is sent to /signin rather than challenged; there is nothing to protect
        // about signing out, and the antiforgery token keeps other sites from doing it.
        app.MapPost(
                "/account/signout",
                async (HttpContext context) =>
                {
                    // The antiforgery middleware only records its verdict; the endpoint has to act on it.
                    if (context.Features.Get<IAntiforgeryValidationFeature>() is { IsValid: false })
                    {
                        // With a body, so the status code pages do not re-execute a page for it.
                        return Results.Text("The request could not be verified.", statusCode: StatusCodes.Status400BadRequest);
                    }

                    RevokeSession(context);
                    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return Results.Redirect("/signin");
                }
            )
            .WithMetadata(new RequireAntiforgeryTokenAttribute())
            .AllowAnonymous();

        // Where the circuit sends a user whose session ended.
        app.MapGet(
                "/account/expired",
                async (HttpContext context) =>
                {
                    RevokeSession(context);
                    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return Results.Redirect("/signin?expired=1");
                }
            )
            .AllowAnonymous();

        return app;
    }
}
