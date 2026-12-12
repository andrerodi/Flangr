using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Security.Claims;
using System.Text.Json;

namespace AndRod.Flangr.EnterpriseSignIn.Oidc;

/// <summary>
/// Sign-in with an OpenID Connect provider: the code flow with PKCE and a client secret. The handler is always
/// registered; its options come from the enterprise sign-in settings and are rebuilt whenever those change.
/// </summary>
public static class OidcSetup
{
    public const string SCHEME = "oidc";

    /// <summary>Marks a challenge as a test run: it shows what the provider sent and signs nobody in.</summary>
    public const string TEST_ITEM = "flangr:test";

    /// <summary>Where a failed sign-in ends: the core's sign-in page says the identity provider sign-in failed.</summary>
    internal const string EXTERNAL_ERROR = "/signin?error=external";

    private const string TEST_RESULT_PAGE = "/settings/sign-in/oidc-test/";

    internal static IServiceCollection AddOidc(this IServiceCollection services)
    {
        services.AddAuthentication().AddOpenIdConnect(SCHEME, _ => { });
        services.AddSingleton<IConfigureOptions<OpenIdConnectOptions>, ConfigureOidcOptions>();
        services.AddSingleton<OidcTestResults>();
        return services;
    }

    internal static IEndpointRouteBuilder MapOidcEndpoints(this IEndpointRouteBuilder app)
    {
        // Anonymous: this is how a signed-out user starts the sign-in.
        app.MapGet(
                "/account/oidc",
                (string? returnUrl, EnterpriseSettingsCache settings) =>
                    IsAvailable(settings.CurrentOrOff.Oidc)
                        ? Results.Challenge(
                            new AuthenticationProperties
                            {
                                RedirectUri = RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : "/",
                            },
                            [SCHEME]
                        )
                        : Results.NotFound()
            )
            .AllowAnonymous();

        app.MapGet(
                "/account/oidc/test",
                (EnterpriseSettingsCache settings) =>
                {
                    // Not loaded: the plugin failed to start, so there is nothing to test.
                    if (!settings.IsLoaded)
                    {
                        return Results.NotFound();
                    }

                    // Works while OIDC is still off, so mistakes show up before users hit them.
                    if (!IsComplete(settings.CurrentOrOff.Oidc))
                    {
                        return Results.Text(
                            "OpenID Connect settings are incomplete (authority and client id are required).",
                            statusCode: StatusCodes.Status400BadRequest
                        );
                    }

                    AuthenticationProperties properties = new() { RedirectUri = "/" };
                    properties.Items[TEST_ITEM] = "1";
                    return Results.Challenge(properties, [SCHEME]);
                }
            )
            .RequireAuthorization(nameof(Role.Admin));

        return app;
    }

    /// <summary>Whether users can sign in with OpenID Connect now: OIDC is on and complete.</summary>
    internal static bool IsAvailable(OidcSettings oidc) =>
        oidc.Enabled && IsComplete(oidc);

    private static bool IsTestRun(AuthenticationProperties? properties) =>
        properties?.Items.TryGetValue(TEST_ITEM, out string? test) == true && test == "1";

    /// <summary>
    /// Whether the settings are enough to talk to the provider: an absolute https authority and a client id.
    /// Says nothing about <see cref="OidcSettings.Enabled"/>; an admin tests before turning it on.
    /// </summary>
    public static bool IsComplete(OidcSettings oidc)
    {
        ArgumentNullException.ThrowIfNull(oidc);

        return Uri.TryCreate(oidc.Authority, UriKind.Absolute, out Uri? authority)
            && authority.Scheme == Uri.UriSchemeHttps
            && !string.IsNullOrWhiteSpace(oidc.ClientId);
    }

    /// <summary>
    /// The values of <paramref name="claimType"/>: repeated claims, a JSON array in one claim, or both.
    /// Compared ignoring case, as <see cref="GroupRoleMapping.HighestRole"/> does.
    /// </summary>
    public static IReadOnlySet<string> ReadGroups(ClaimsPrincipal principal, string claimType)
    {
        ArgumentNullException.ThrowIfNull(principal);

        HashSet<string> groups = new(StringComparer.OrdinalIgnoreCase);
        foreach (Claim claim in principal.FindAll(claimType))
        {
            if (claim.Value.TrimStart().StartsWith('[') && TryReadJsonArray(claim.Value, groups))
            {
                continue;
            }

            groups.Add(claim.Value);
        }

        return groups;
    }

    private static bool TryReadJsonArray(string value, HashSet<string> groups)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (JsonElement element in document.RootElement.EnumerateArray())
            {
                groups.Add(element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText());
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Turns the provider's identity into a session of ours, or refuses it; in a test run keeps what the provider
    /// sent for the result page and signs nobody in.
    /// </summary>
    internal static Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        IServiceProvider services = context.HttpContext.RequestServices;
        OidcSettings settings = services.GetRequiredService<EnterpriseSettingsCache>().CurrentOrOff.Oidc;
        ClaimsPrincipal external = context.Principal ?? new ClaimsPrincipal();
        Role? role = GroupRoleMapping.HighestRole(settings.Mappings, ReadGroups(external, settings.RoleClaim));

        if (IsTestRun(context.Properties))
        {
            string id = services
                .GetRequiredService<OidcTestResults>()
                .Add(new OidcTestResult([.. external.Claims.Select(c => (c.Type, c.Value))], role));
            context.HandleResponse();
            context.Response.Redirect(TEST_RESULT_PAGE + Uri.EscapeDataString(id));
            return Task.CompletedTask;
        }

        // The options also work while OIDC is off, for test runs; a real sign-in still needs it on.
        if (!settings.Enabled)
        {
            context.Fail("OpenID Connect sign-in is off");
            return Task.CompletedTask;
        }

        string? subject = external.FindFirstValue("sub");
        if (string.IsNullOrEmpty(subject))
        {
            context.Fail("the token has no subject");
            return Task.CompletedTask;
        }

        if (role is not { } granted)
        {
            context.Fail("no mapped group");
            return Task.CompletedTask;
        }

        string userName = external.FindFirstValue("preferred_username") ?? subject;
        string displayName = external.FindFirstValue("name") ?? userName;
        context.Principal = services
            .GetRequiredService<ISessionStarter>()
            .Start(
                new AuthenticatedUser(
                    "oidc:" + subject,
                    userName,
                    displayName,
                    EnterpriseSignInMethods.OpenIdConnect,
                    granted,
                    null
                )
            );
        return Task.CompletedTask;
    }

    /// <summary>
    /// A failed test run shows the admin why on the result page; any other failure of the provider round trip ends
    /// on the sign-in page, without details.
    /// </summary>
    internal static Task OnRemoteFailureAsync(RemoteFailureContext context)
    {
        if (IsTestRun(context.Properties))
        {
            // Only the message: it names what went wrong (invalid_client, issuer, redirect URI) and holds no secret.
            string error = context.Failure?.Message is { Length: > 0 } message ? message : "The sign-in failed.";
            string id = context
                .HttpContext.RequestServices.GetRequiredService<OidcTestResults>()
                .Add(new OidcTestResult([], null, error));
            context.Response.Redirect(TEST_RESULT_PAGE + Uri.EscapeDataString(id));
            context.HandleResponse();
            return Task.CompletedTask;
        }

        context.Response.Redirect(EXTERNAL_ERROR);
        context.HandleResponse();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Maps the OpenID Connect part of the enterprise sign-in settings onto the handler's options, and drops the cached
/// options when the settings change so the next request builds them again.
/// </summary>
internal sealed class ConfigureOidcOptions : IConfigureNamedOptions<OpenIdConnectOptions>
{
    // With incomplete settings: a configuration that needs no metadata download, so the options validate offline.
    private static readonly OpenIdConnectConfiguration EmptyConfiguration = new();

    private readonly EnterpriseSettingsCache _settings;

    public ConfigureOidcOptions(EnterpriseSettingsCache settings, IOptionsMonitorCache<OpenIdConnectOptions> cache)
    {
        _settings = settings;
        // Both are singletons, so the subscription lives exactly as long as the cache it clears.
        settings.Changed += () => cache.TryRemove(OidcSetup.SCHEME);
    }

    public void Configure(OpenIdConnectOptions options) => Configure(Options.DefaultName, options);

    public void Configure(string? name, OpenIdConnectOptions options)
    {
        if (name != OidcSetup.SCHEME)
        {
            return;
        }

        // Not loaded (the plugin failed to start): the handler stays registered and the authentication middleware
        // builds its options on every request, so they must still build; the placeholder below then stands in.
        OidcSettings oidc = _settings.CurrentOrOff.Oidc;

        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.CallbackPath = "/signin-oidc";
        options.SignedOutCallbackPath = "/signout-callback-oidc";
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.UsePkce = true;
        options.SaveTokens = false;
        options.MapInboundClaims = false;
        options.Events.OnTokenValidated = OidcSetup.OnTokenValidatedAsync;
        options.Events.OnRemoteFailure = OidcSetup.OnRemoteFailureAsync;

        // Built from the saved settings even while OIDC is off, so an admin can test them first; the
        // placeholder only stands in when they cannot work at all.
        if (!OidcSetup.IsComplete(oidc))
        {
            options.ClientId = "oidc-disabled";
            options.Configuration = EmptyConfiguration;
            return;
        }

        options.Authority = oidc.Authority;
        options.ClientId = oidc.ClientId;
        options.ClientSecret = oidc.ClientSecret.IsEmpty ? null : oidc.ClientSecret.Value;
        options.Scope.Clear();
        foreach (
            string scope in (string[])["openid", "profile", .. oidc.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries)]
        )
        {
            if (!options.Scope.Contains(scope))
            {
                options.Scope.Add(scope);
            }
        }
    }
}
