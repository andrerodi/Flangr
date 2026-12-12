using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.Web.Testing;
using Ardalis.Result;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Collections;
using System.Net;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;

namespace AndRod.Flangr.EnterpriseSignIn.Tests;

/// <summary>
/// The gateway on an <see cref="AppFactory"/> with the built plugin installed in its plugins folder, loaded the way
/// an installed gateway loads it: in its own load context, so its types are not the ones this project references.
/// </summary>
public sealed partial class EnterprisePluginFixture : IDisposable
{
    /// <summary>The plugin's folder, DLL and load context name.</summary>
    public const string FOLDER = "AndRod.Flangr.EnterpriseSignIn";

    private const string SETTINGS_NAMESPACE = "AndRod.Flangr.EnterpriseSignIn.Settings.";

    private const string PASSWORD = "correct horse battery";

    // Copied there by this project's build (CopyEnterprisePlugin).
    private static readonly string BuiltPlugin = Path.Combine(AppContext.BaseDirectory, "enterprise-plugin");

    private static int _nextClient;

    private readonly AppFactory _factory = new();
    private readonly PluginFolders _plugins = new();
    private Assembly? _pluginAssembly;

    public EnterprisePluginFixture()
        : this(null) { }

    /// <param name="configureServices">Runs on the application's services after the plugin registered its own.</param>
    public EnterprisePluginFixture(Action<IServiceCollection>? configureServices)
    {
        _plugins.AddBuilt(BuiltPlugin, FOLDER);
        App = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Plugins:Directory", _plugins.Root);
            builder.ConfigureTestServices(FindPluginAssembly);
            if (configureServices is not null)
            {
                builder.ConfigureTestServices(configureServices);
            }
        });
    }

    /// <summary>The application; it starts on first use.</summary>
    public WebApplicationFactory<Program> App { get; }

    /// <summary>The SQLite file of the application; tests may prepare it before the application starts.</summary>
    public string DatabasePath => _factory.DatabasePath;

    /// <summary>The clock of the application.</summary>
    public ShiftedTimeProvider Time => _factory.Time;

    // Runs once, when the application is built, after the plugin registered its services.
    private void FindPluginAssembly(IServiceCollection services) =>
        // Only this application's registrations, so another test's copy of the plugin is never picked.
        _pluginAssembly = services
            .Select(d => d.ServiceType.Assembly)
            .FirstOrDefault(a => AssemblyLoadContext.GetLoadContext(a)?.Name == FOLDER && a.GetName().Name == FOLDER);

    /// <summary>
    /// A service the plugin registered, by the full name of its type in the plugin's own load context; read it with
    /// reflection, as its type is not the one this project references.
    /// </summary>
    public object GetPluginService(string typeName)
    {
        // Starts the application first, which finds the plugin's assembly.
        IServiceProvider services = App.Services;
        AssemblyLoadContext context =
            AssemblyLoadContext.GetLoadContext(_pluginAssembly ?? throw new InvalidOperationException("The plugin was not loaded."))
            ?? throw new InvalidOperationException("The plugin was not loaded.");
        Type type =
            context.Assemblies.Select(a => a.GetType(typeName)).FirstOrDefault(t => t is not null)
            ?? throw new InvalidOperationException($"{typeName} is not in the plugin's load context.");
        return services.GetRequiredService(type);
    }

    /// <summary>
    /// Saves the OpenID Connect settings through the plugin's settings service, as the settings page does.
    /// <paramref name="input"/> is this project's type, copied into the plugin's.
    /// </summary>
    public Task SaveOidcAsync(OidcSettingsInput input) =>
        SaveAsync(
            nameof(EnterpriseSettingsService.UpdateOidcAsync),
            "OpenID Connect",
            nameof(OidcSettingsInput),
            input.Enabled,
            input.DisplayName,
            input.Authority,
            input.ClientId,
            input.NewClientSecret,
            input.Scopes,
            input.RoleClaim,
            PluginMappings(input.Mappings)
        );

    /// <summary>
    /// Saves the Active Directory settings through the plugin's settings service, as the settings page does.
    /// <paramref name="input"/> is this project's type, copied into the plugin's.
    /// </summary>
    public Task SaveActiveDirectoryAsync(ActiveDirectorySettingsInput input)
    {
        Type securityType = PluginAssembly.GetType(SETTINGS_NAMESPACE + nameof(DirectorySecurity), throwOnError: true)!;
        return SaveAsync(
            nameof(EnterpriseSettingsService.UpdateActiveDirectoryAsync),
            "Active Directory",
            nameof(ActiveDirectorySettingsInput),
            input.Enabled,
            input.Host,
            input.Port,
            Enum.ToObject(securityType, (int)input.Security),
            input.SearchBase,
            input.ServiceAccount,
            input.NewServiceAccountPassword,
            PluginMappings(input.Mappings)
        );
    }

    /// <summary>The plugin's main assembly in its own load context; starts the application, which finds it.</summary>
    public Assembly PluginAssembly
    {
        get
        {
            _ = App.Services;
            return _pluginAssembly ?? throw new InvalidOperationException("The plugin was not loaded.");
        }
    }

    private IList PluginMappings(IEnumerable<GroupRoleMapping> source)
    {
        Type mappingType = PluginAssembly.GetType(SETTINGS_NAMESPACE + nameof(GroupRoleMapping), throwOnError: true)!;
        IList mappings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(mappingType))!;
        foreach (GroupRoleMapping mapping in source)
        {
            mappings.Add(Activator.CreateInstance(mappingType, mapping.Group, mapping.Role));
        }

        return mappings;
    }

    // Calls the plugin's settings service with a copy of the input, built in the plugin's own types.
    private async Task SaveAsync(string method, string what, string inputType, params object?[] inputArguments)
    {
        Assembly plugin = PluginAssembly;
        object copy = Activator.CreateInstance(
            plugin.GetType(SETTINGS_NAMESPACE + inputType, throwOnError: true)!,
            inputArguments
        )!;

        using IServiceScope scope = App.Services.CreateScope();
        object service = scope.ServiceProvider.GetRequiredService(
            plugin.GetType(SETTINGS_NAMESPACE + nameof(EnterpriseSettingsService), throwOnError: true)!
        );
        Task saving = (Task)
            service.GetType().GetMethod(method)!.Invoke(service, [copy, TestContext.Current.CancellationToken])!;
        await saving;
        Result result = (Result)saving.GetType().GetProperty(nameof(Task<Result>.Result))!.GetValue(saving)!;
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(
                $"Saving the {what} settings answered {result.Status}: "
                    + string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage))
            );
        }
    }

    /// <summary>A client signed in with a new local account of <paramref name="role"/>.</summary>
    public async Task<HttpClient> SignedInAsync(Role role)
    {
        HttpClient client = App.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }
        );
        int n = Interlocked.Increment(ref _nextClient);
        client.DefaultRequestHeaders.Add(AppFactory.CLIENT_IP_HEADER, $"10.5.{n / 250}.{n % 250 + 1}");

        string name = "user" + Guid.NewGuid().ToString("N")[..10];
        using (IServiceScope scope = App.Services.CreateScope())
        {
            UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
            IdentityResult created = await users.CreateAsync(
                new LocalUser { UserName = name, DisplayName = name + " Display", Role = role },
                PASSWORD
            );
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Code)));
            }
        }

        string html = await client.GetStringAsync("/signin", TestContext.Current.CancellationToken);
        string token = WebUtility.HtmlDecode(TokenInput().Match(html).Groups[1].Value);
        HttpResponseMessage response = await client.PostAsync(
            "/signin",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["_handler"] = "signin",
                    ["Input.UserName"] = name,
                    ["Input.Password"] = PASSWORD,
                }
            ),
            TestContext.Current.CancellationToken
        );
        if (response.StatusCode != HttpStatusCode.Found)
        {
            throw new InvalidOperationException($"Sign-in answered {response.StatusCode}.");
        }

        return client;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    public void Dispose()
    {
        App.Dispose();
        _factory.Dispose();
        _plugins.Dispose();
    }
}
