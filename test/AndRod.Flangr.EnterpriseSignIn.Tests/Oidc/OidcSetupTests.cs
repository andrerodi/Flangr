using System.Security.Claims;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Oidc;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using AndRod.Flangr.Web.Testing;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Oidc;

/// <summary>The parts of the OpenID Connect sign-in that need no application.</summary>
public sealed class OidcSetupTests
{
    private static ClaimsPrincipal IdpPrincipal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "idp"));

    [Fact]
    public void Constants_StayAsTheyWere()
    {
        Assert.Equal("oidc", OidcSetup.SCHEME);
        Assert.Equal("flangr:test", OidcSetup.TEST_ITEM);
    }

    [Fact]
    public void RoleFromClaims_JsonArrayAndRepeatedClaims_BothWork()
    {
        IReadOnlySet<string> repeated = OidcSetup.ReadGroups(
            IdpPrincipal(("groups", "ops"), ("groups", "admins"), ("other", "x")),
            "groups"
        );
        IReadOnlySet<string> json = OidcSetup.ReadGroups(IdpPrincipal(("groups", "[\"ops\",\"admins\"]")), "groups");
        IReadOnlySet<string> none = OidcSetup.ReadGroups(IdpPrincipal(("other", "ops")), "groups");

        Assert.Equal(new HashSet<string> { "ops", "admins" }, repeated);
        Assert.Equal(new HashSet<string> { "ops", "admins" }, json);
        Assert.Empty(none);
    }

    [Theory]
    [InlineData("https://idp.test", "client-1", true)]
    [InlineData("http://idp.test", "client-1", false)]
    [InlineData("idp.test", "client-1", false)]
    [InlineData("", "client-1", false)]
    [InlineData("https://idp.test", " ", false)]
    public void IsComplete_NeedsAnHttpsAuthorityAndAClientId(string authority, string clientId, bool expected)
    {
        OidcSettings oidc = OidcSettings.Disabled with { Authority = authority, ClientId = clientId };

        Assert.Equal(expected, OidcSetup.IsComplete(oidc));
    }

    [Fact]
    public void TestResults_KeepAtMostAHundred_DroppingTheOldest()
    {
        OidcTestResults results = new(TimeProvider.System);
        string first = results.Add(new OidcTestResult([("n", "0")], null));
        List<string> rest =
        [
            .. Enumerable.Range(1, 100).Select(i => results.Add(new OidcTestResult([("n", i.ToString())], null))),
        ];

        Assert.Null(results.Get(first));
        Assert.All(rest, id => Assert.NotNull(results.Get(id)));
    }

    [Fact]
    public void TestResults_ExpireAfterFiveMinutes()
    {
        ShiftedTimeProvider time = new();
        OidcTestResults results = new(time);
        string id = results.Add(new OidcTestResult([("sub", "x")], Role.Viewer));
        Assert.NotNull(results.Get(id));

        time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        Assert.Null(results.Get(id));
        Assert.Null(results.Get("unknown"));
    }

    // The plugin failed to start, so its settings never loaded; the handler is still registered and the
    // authentication middleware builds its options on every request, so they must build: the offline placeholder.
    [Fact]
    public async Task Options_SettingsNotLoaded_UsePlaceholder()
    {
        await using EnterpriseTestHost host = new();
        ConfigureOidcOptions configure = new(host.Cache, new OptionsCache<OpenIdConnectOptions>());
        OpenIdConnectOptions options = new();

        configure.Configure(OidcSetup.SCHEME, options);

        Assert.Equal("oidc-disabled", options.ClientId);
        Assert.NotNull(options.Configuration);
        Assert.Null(options.Authority);
    }
}
