using System.Runtime.Versioning;
using AndRod.Flangr.Web.Plugins;
using AndRod.Flangr.Web.Testing;

namespace AndRod.Flangr.Web.Tests.Plugins;

public sealed class PendingPluginsTests : IDisposable
{
    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private string Pending(string name) => Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER, name);

    private static void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }

    [Fact]
    public void Apply_MovesPendingIntoPlace()
    {
        Write(Path.Combine(Pending("Acme.Extra"), "Acme.Extra.dll"));

        IReadOnlyList<PendingInstall> installed = PendingPlugins.Apply(_plugins.Root);

        Assert.Equal([new PendingInstall("Acme.Extra", null)], installed);
        Assert.True(File.Exists(Path.Combine(_plugins.Root, "Acme.Extra", "Acme.Extra.dll")));
        Assert.False(Directory.Exists(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER)));
    }

    [Fact]
    public void Apply_RemovesFilesTheNewVersionDropped()
    {
        Write(Path.Combine(_plugins.Root, "Acme.Extra", "gone.dll"));
        Write(Path.Combine(Pending("Acme.Extra"), "Acme.Extra.dll"));

        PendingPlugins.Apply(_plugins.Root);

        Assert.False(File.Exists(Path.Combine(_plugins.Root, "Acme.Extra", "gone.dll")));
        Assert.True(File.Exists(Path.Combine(_plugins.Root, "Acme.Extra", "Acme.Extra.dll")));
    }

    [Fact]
    public void Apply_NoPendingFolder_ReturnsEmpty()
    {
        Assert.Empty(PendingPlugins.Apply(_plugins.Root));
        Assert.Empty(PendingPlugins.Apply(Path.Combine(_plugins.Root, "missing")));
    }

    [Fact]
    public void Names_ListsPending()
    {
        Write(Path.Combine(Pending("B.Two"), "B.Two.dll"));
        Write(Path.Combine(Pending("A.One"), "A.One.dll"));
        Directory.CreateDirectory(Pending(".tmp-123"));

        Assert.Equal(["A.One", "B.Two"], PendingPlugins.Names(_plugins.Root));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")] // and skipped there
    public void Apply_UnreadablePending_ReportsAndDoesNotThrow()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are a Unix test.");
        string pending = Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER);
        Directory.CreateDirectory(Path.Combine(pending, "Acme.Extra"));
        File.SetUnixFileMode(pending, UnixFileMode.None);
        try
        {
            PendingInstall install = Assert.Single(PendingPlugins.Apply(_plugins.Root));

            Assert.Equal(PluginPackage.PENDING_FOLDER, install.Name);
            Assert.NotNull(install.Problem);
        }
        finally
        {
            File.SetUnixFileMode(pending, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Apply_RemovesLeftoverWorkFolders()
    {
        Directory.CreateDirectory(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER, ".tmp-1", "x"));
        Directory.CreateDirectory(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER, ".del-2", "x"));

        PendingPlugins.Apply(_plugins.Root);

        Assert.False(Directory.Exists(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER)));
    }
}
