using AndRod.Flangr.Domain.Security;
using System.Net;
using System.Text.RegularExpressions;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;

/// <summary>The built plugin, installed in a plugins folder, starts with the gateway.</summary>
public sealed partial class PluginStartupTests : IDisposable
{
    private readonly EnterprisePluginFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task InstalledPlugin_IsLoaded()
    {
        HttpClient client = await _fixture.SignedInAsync(Role.Admin);

        HttpResponseMessage response = await client.GetAsync("/settings/plugins", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        string text = Whitespace().Replace(Tags().Replace(html, " "), " ");
        Assert.Matches(@"Enterprise sign-in built for gateway \d+\.\d+ Running", text);
    }

    [Fact]
    public void InstalledPlugin_MigratesAndLoadsItsSettings()
    {
        object cache = _fixture.GetPluginService("AndRod.Flangr.EnterpriseSignIn.Settings.EnterpriseSettingsCache");

        // Current throws until the plugin's start migrated its tables and loaded the default row.
        object current = cache.GetType().GetProperty("Current")!.GetValue(cache)!;
        object ad = current.GetType().GetProperty("ActiveDirectory")!.GetValue(current)!;
        Assert.False((bool)ad.GetType().GetProperty("Enabled")!.GetValue(ad)!);
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
