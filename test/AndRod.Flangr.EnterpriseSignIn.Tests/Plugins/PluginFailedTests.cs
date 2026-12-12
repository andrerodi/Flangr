using System.Net;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Plugins;
using AndRod.Flangr.Web.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;

/// <summary>
/// The installed plugin fails to start (here: its first migration finds its table already there; in the field, for
/// example, a database restored without its old key ring). The gateway still lets local users sign in.
/// </summary>
public sealed class PluginFailedTests : IAsyncLifetime
{
    private readonly EnterprisePluginFixture _fixture = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // Before the application starts, so the plugin's migration fails on it.
        await using SqliteConnection connection = new($"Data Source={_fixture.DatabasePath};Pooling=False");
        await connection.OpenAsync(Ct);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE \"EnterpriseSignIn_Settings\" (\"Id\" INTEGER NOT NULL PRIMARY KEY);";
        await command.ExecuteNonQueryAsync(Ct);
    }

    public ValueTask DisposeAsync()
    {
        _fixture.Dispose();
        return ValueTask.CompletedTask;
    }

    private HttpClient NewClient()
    {
        HttpClient client = _fixture.App.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, "10.15.0.1");
        return client;
    }

    [Fact]
    public void Plugin_IsMarkedFailed()
    {
        PluginEntry entry = Assert.Single(_fixture.App.Services.GetRequiredService<PluginCatalog>().Entries);

        Assert.Equal(PluginState.Failed, entry.State);
    }

    [Fact]
    public async Task SignInPage_Loads()
    {
        HttpResponseMessage response = await NewClient().GetAsync("/signin", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task LocalSignIn_Works()
    {
        HttpClient client = await _fixture.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/plugins", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SignInPage_HasNoOidcButton()
    {
        string html = await NewClient().GetStringAsync("/signin", Ct);

        Assert.DoesNotContain("/account/oidc", html);
    }

    // A failed plugin's endpoints are not mapped; were they, the endpoints themselves answer 404 too.
    [Theory]
    [InlineData("/account/oidc?returnUrl=%2F")]
    [InlineData("/account/oidc/test")]
    public async Task OidcEndpoints_AreUnavailable(string url)
    {
        HttpClient client = await _fixture.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync(url, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
