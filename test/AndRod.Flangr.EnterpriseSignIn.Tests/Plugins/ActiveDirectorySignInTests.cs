using System.Net;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Web.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Plugins;

/// <summary>The installed plugin's Active Directory slots, with Active Directory still switched off.</summary>
public sealed partial class ActiveDirectorySignInTests : IDisposable
{
    private const string PLUGIN_NAMESPACE = "AndRod.Flangr.EnterpriseSignIn.ActiveDirectory.";

    private readonly EnterprisePluginFixture _fixture = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void InstalledPlugin_RegistersItsActiveDirectorySlots()
    {
        using IServiceScope scope = _fixture.App.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;

        Assert.Contains(services.GetServices<IPasswordSignInMethod>(), m => IsPlugins(m, "ActiveDirectoryPasswordSignIn"));
        Assert.Contains(
            services.GetServices<ISessionCheck>(),
            c => c.Method == SignInMethod.From("ActiveDirectory") && IsPlugins(c, "ActiveDirectorySessionCheck")
        );
        Assert.Contains(services.GetServices<IUserNameClashCheck>(), c => IsPlugins(c, "DirectoryNameClashCheck"));
    }

    // The gateway has no LDAP library of its own: the plugin folder must carry the one for this platform. The file at
    // the folder's root only throws PlatformNotSupportedException; the real ones are under runtimes/<os>/lib.
    [Fact]
    public void InstalledPlugin_CarriesTheLdapLibraryForThisPlatform()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "enterprise-plugin");
        AssemblyDependencyResolver resolver = new(Path.Combine(folder, EnterprisePluginFixture.FOLDER + ".dll"));

        string? path = resolver.ResolveAssemblyToPath(new AssemblyName("System.DirectoryServices.Protocols"));

        Assert.NotNull(path);
        Assert.StartsWith(Path.Combine(folder, "runtimes") + Path.DirectorySeparatorChar, path);
        Assert.True(File.Exists(path), path);
    }

    [Fact]
    public async Task NameClash_PluginInstalledAdOff_ReturnsNull()
    {
        using IServiceScope scope = _fixture.App.Services.CreateScope();

        foreach (IUserNameClashCheck check in scope.ServiceProvider.GetServices<IUserNameClashCheck>())
        {
            Assert.Null(await check.FindClashAsync("jdoe", Ct));
        }
    }

    [Fact]
    public async Task SignIn_AdUserName_PluginInstalledAdOff_IsRejected()
    {
        HttpClient client = _fixture.App.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, "10.6.0.1");
        string token = WebUtility.HtmlDecode(TokenInput().Match(await client.GetStringAsync("/signin", Ct)).Groups[1].Value);

        HttpResponseMessage response = await client.PostAsync(
            "/signin",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["_handler"] = "signin",
                    ["Input.UserName"] = @"CORP\jdoe",
                    ["Input.Password"] = "a directory password",
                }
            ),
            Ct
        );
        string html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("User name or password is wrong.", html);
        Assert.DoesNotContain("Sign-in is not possible right now.", html);
        Assert.DoesNotContain(response.Headers, h => h.Key == "Set-Cookie");
    }

    private static bool IsPlugins(object service, string typeName) =>
        service.GetType().FullName == PLUGIN_NAMESPACE + typeName;

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();
}
