namespace AndRod.Flangr.Web.Testing;

/// <summary>A temporary plugins folder that tests fill with working and broken plugins.</summary>
public sealed class PluginFolders : IDisposable
{
    /// <summary>The folder and DLL name of the test plugin (TestPlugin.FOLDER; not referenced, so copied).</summary>
    public const string TEST_PLUGIN = "AndRod.Flangr.Web.TestPlugin";

    /// <summary>The name the test plugin gives itself (TestPlugin.NAME).</summary>
    public const string TEST_PLUGIN_NAME = "Test plugin";

    // Copied there by the test project's build, out of this output root so it is never shared with the host.
    private static readonly string BuiltTestPlugin = Path.Combine(AppContext.BaseDirectory, "test-plugin");

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "flangr-plugins-" + Guid.NewGuid().ToString("N"));

    public PluginFolders()
    {
        Directory.CreateDirectory(Root);
    }

    /// <summary>A built plugin output folder, copied into a plugin folder of the given name.</summary>
    public void AddBuilt(string builtFolder, string folder) => CopyDirectory(builtFolder, Path.Combine(Root, folder));

    /// <summary>The test plugin in a folder of the given name, its DLL and deps file renamed to match.</summary>
    public void AddTestPlugin(string folder = TEST_PLUGIN)
    {
        AddBuilt(BuiltTestPlugin, folder);
        string target = Path.Combine(Root, folder);
        if (folder != TEST_PLUGIN)
        {
            File.Move(Path.Combine(target, TEST_PLUGIN + ".dll"), Path.Combine(target, folder + ".dll"));
            File.Move(Path.Combine(target, TEST_PLUGIN + ".deps.json"), Path.Combine(target, folder + ".deps.json"));
        }
    }

    /// <summary>The test plugin without its private dependency Humanizer.</summary>
    public void AddTestPluginWithoutHumanizer()
    {
        AddTestPlugin();
        File.Delete(Path.Combine(Root, TEST_PLUGIN, "Humanizer.dll"));
    }

    /// <summary>The test plugin with the marker file that makes its constructor throw.</summary>
    public void AddTestPluginThrowingInConstructor()
    {
        AddTestPlugin();
        File.WriteAllText(Path.Combine(Root, TEST_PLUGIN, "throw-in-constructor"), "");
    }

    /// <summary>A folder whose DLL is no .NET assembly at all.</summary>
    public void AddGarbage(string folder)
    {
        Directory.CreateDirectory(Path.Combine(Root, folder));
        File.WriteAllBytes(Path.Combine(Root, folder, folder + ".dll"), [0x47, 0x61, 0x72, 0x62, 0x61, 0x67, 0x65]);
    }

    /// <summary>A folder holding a .NET assembly that has no plugin in it.</summary>
    public void AddAssemblyWithoutPlugin(string folder)
    {
        Directory.CreateDirectory(Path.Combine(Root, folder));
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "AndRod.Flangr.Base.dll"),
            Path.Combine(Root, folder, folder + ".dll")
        );
    }

    public void AddEmptyFolder(string folder) => Directory.CreateDirectory(Path.Combine(Root, folder));

    /// <summary>A DLL straight in the plugins folder instead of in a folder of its own.</summary>
    public void AddLooseDll(string fileName) =>
        File.Copy(Path.Combine(AppContext.BaseDirectory, "AndRod.Flangr.Base.dll"), Path.Combine(Root, fileName));

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A leftover temp folder is harmless; a loaded DLL may still be locked on Windows.
        }
    }
}
