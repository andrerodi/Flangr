using AndRod.Flangr.Web.Testing;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.Versioning;
using AndRod.Flangr.Plugins;
using AndRod.Flangr.Web.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute;

namespace AndRod.Flangr.Web.Tests.Plugins;

public sealed class PluginCatalogTests : IDisposable
{
    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private PluginEntry LoadSingle(Version? hostVersion = null)
    {
        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, hostVersion ?? PluginCatalog.HostVersion);
        return Assert.Single(catalog.Entries);
    }

    [Fact]
    public void Load_IgnoresDotFolders()
    {
        Directory.CreateDirectory(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER, "Foo"));

        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);

        Assert.Empty(catalog.Entries);
    }

    [Fact]
    public void Load_MissingDirectory_HasNoEntries()
    {
        PluginCatalog catalog = PluginCatalog.Load(Path.Combine(_plugins.Root, "missing"), PluginCatalog.HostVersion);

        Assert.Empty(catalog.Entries);
        Assert.Empty(catalog.Assemblies);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")] // and skipped there
    public void Load_UnreadableDirectory_IsOneSkippedEntry()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are a Unix test.");
        string directory = Path.Combine(_plugins.Root, "unreadable");
        Directory.CreateDirectory(directory);
        File.SetUnixFileMode(directory, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanList(directory), "Running as root, which reads every folder.");

            PluginCatalog catalog = PluginCatalog.Load(directory, PluginCatalog.HostVersion);

            PluginEntry entry = Assert.Single(catalog.Entries);
            Assert.Equal(directory, entry.Folder);
            Assert.Equal(PluginState.Skipped, entry.State);
            Assert.StartsWith("The plugins folder could not be read: ", entry.Problem);
            Assert.Empty(catalog.Assemblies);
        }
        finally
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static bool CanList(string directory)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(directory).Any();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    [Fact]
    public void Load_TestPlugin_IsRunningWithItsNameAndVersion()
    {
        _plugins.AddTestPlugin();

        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);

        PluginEntry entry = Assert.Single(catalog.Entries);
        Assert.Equal(
            new PluginEntry(
                PluginFolders.TEST_PLUGIN,
                PluginFolders.TEST_PLUGIN_NAME,
                new Version(0, 1, 0, 0),
                PluginState.Running,
                null
            ),
            entry
        );
        Assembly assembly = Assert.Single(catalog.Assemblies);
        Assert.Equal(PluginFolders.TEST_PLUGIN, assembly.GetName().Name);
        // Loaded from the plugin's folder, not shared with the host.
        Assert.NotSame(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(assembly));
    }

    [Fact]
    public void Load_OtherMinorVersion_IsSkipped()
    {
        _plugins.AddTestPlugin();

        PluginEntry entry = LoadSingle(new Version(0, 2, 0));

        Assert.Equal(PluginState.Skipped, entry.State);
        Assert.Equal("AndRod.Flangr.Web.TestPlugin needs gateway 0.1; this is 0.2.", entry.Problem);
    }

    [Fact]
    public void Load_OtherPatchVersion_IsRunning()
    {
        _plugins.AddTestPlugin();

        PluginEntry entry = LoadSingle(new Version(0, 1, 7));

        Assert.Equal(PluginState.Running, entry.State);
    }

    [Fact]
    public void Load_NotANetAssembly_IsSkipped()
    {
        _plugins.AddGarbage("Garbage");

        PluginEntry entry = LoadSingle();

        Assert.Equal(new PluginEntry("Garbage", null, null, PluginState.Skipped, "Not a .NET assembly."), entry);
    }

    [Fact]
    public void Load_AssemblyWithoutPlugin_IsSkipped()
    {
        _plugins.AddAssemblyWithoutPlugin("NoPlugin");

        PluginEntry entry = LoadSingle();

        Assert.Equal(new PluginEntry("NoPlugin", null, null, PluginState.Skipped, "Not a gateway plugin."), entry);
    }

    [Fact]
    public void Load_FolderWithoutItsDll_IsSkipped()
    {
        _plugins.AddEmptyFolder("Empty");

        PluginEntry entry = LoadSingle();

        Assert.Equal(new PluginEntry("Empty", null, null, PluginState.Skipped, "No Empty.dll in the folder."), entry);
    }

    [Fact]
    public void Load_LooseDllInRoot_IsSkipped()
    {
        _plugins.AddLooseDll("Loose.dll");

        PluginEntry entry = LoadSingle();

        Assert.Equal(
            new PluginEntry("Loose.dll", null, null, PluginState.Skipped, "Plugins go in a folder of their own."),
            entry
        );
    }

    [Fact]
    public void Load_PluginWithMissingDependency_IsSkipped()
    {
        _plugins.AddTestPluginWithoutHumanizer();

        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);

        PluginEntry entry = Assert.Single(catalog.Entries);
        Assert.Equal(PluginState.Skipped, entry.State);
        Assert.StartsWith("Could not be loaded: ", entry.Problem);
        Assert.Contains("Humanizer", entry.Problem);
        Assert.Empty(catalog.Assemblies);
    }

    [Fact]
    public void Load_TwoPluginsWithTheSameName_SkipsTheSecond()
    {
        _plugins.AddTestPlugin("B");
        _plugins.AddTestPlugin("A");

        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);

        Assert.Collection(
            catalog.Entries,
            a =>
            {
                Assert.Equal("A", a.Folder);
                Assert.Equal(PluginState.Running, a.State);
            },
            b =>
            {
                Assert.Equal("B", b.Folder);
                Assert.Equal(PluginState.Skipped, b.State);
                Assert.Equal("Another plugin is already called Test plugin.", b.Problem);
            }
        );
        Assert.Single(catalog.Assemblies);
    }

    [Fact]
    public void ConfigureServicesThrows_RegistrationsAreRolledBack()
    {
        _plugins.AddTestPlugin();
        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);
        ServiceCollection services = new();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        List<ServiceDescriptor> before = services.ToList();
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TestPlugin:ThrowIn"] = "ConfigureServices" })
            .Build();

        catalog.ConfigureServices(
            new PluginContext(services, configuration, Substitute.For<IHostEnvironment>(), (_, _) => { })
        );

        // The test plugin also removes the core's TimeProvider before it throws.
        Assert.Equal(before, services);
        PluginEntry entry = Assert.Single(catalog.Entries);
        Assert.Equal(PluginState.Skipped, entry.State);
        Assert.StartsWith("Could not be loaded: ", entry.Problem);
        Assert.Empty(catalog.Assemblies);
    }

    [Fact]
    public void Load_ConstructorThrows_ShowsItsOwnMessage()
    {
        _plugins.AddTestPluginThrowingInConstructor();

        PluginEntry entry = LoadSingle();

        Assert.Equal(PluginState.Skipped, entry.State);
        Assert.Equal("Could not be loaded: Test plugin throws in its constructor.", entry.Problem);
    }

    [Fact]
    public void LogStates_SkippedPlugin_IsLoggedWithItsException()
    {
        _plugins.AddTestPluginWithoutHumanizer();
        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);
        FakeLogger logger = new();

        catalog.LogStates(logger);

        FakeLogRecord record = Assert.Single(logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.NotNull(record.Exception);
    }

    [Fact]
    public void LogStates_ConfigureServicesThrows_IsLoggedWithItsException()
    {
        _plugins.AddTestPlugin();
        PluginCatalog catalog = PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TestPlugin:ThrowIn"] = "ConfigureServices" })
            .Build();
        catalog.ConfigureServices(
            new PluginContext(new ServiceCollection(), configuration, Substitute.For<IHostEnvironment>(), (_, _) => { })
        );
        FakeLogger logger = new();

        catalog.LogStates(logger);

        FakeLogRecord record = Assert.Single(logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Equal("Test plugin throws in ConfigureServices.", record.Exception?.Message);
    }
}
