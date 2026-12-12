using System.Net;
using System.Text;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;

/// <summary>
/// The gateway with the installed plugin and a stand-in identity provider whose metadata is served
/// in-process, never from the network. The test host has the OpenID Connect package itself, so the plugin uses the
/// host's options types and the stand-in reaches its handler.
/// </summary>
public sealed class OidcPluginFixture : IAsyncLifetime
{
    public EnterprisePluginFixture Plugin { get; } =
        new(services =>
            services.Configure<OpenIdConnectOptions>(
                OidcSetup.SCHEME,
                o => o.BackchannelHttpHandler = new StubIdentityProvider()
            )
        );

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        Plugin.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Answers the discovery document of whatever authority it is asked for.</summary>
    public sealed class StubIdentityProvider : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Uri uri = request.RequestUri!;
            if (!uri.AbsolutePath.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            string authority = uri.GetLeftPart(UriPartial.Authority);
            string json = $$"""
                {
                  "issuer": "{{authority}}",
                  "authorization_endpoint": "{{authority}}/authorize",
                  "token_endpoint": "{{authority}}/token",
                  "end_session_endpoint": "{{authority}}/logout",
                  "response_types_supported": ["code"],
                  "subject_types_supported": ["public"],
                  "id_token_signing_alg_values_supported": ["RS256"]
                }
                """;
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }
}
