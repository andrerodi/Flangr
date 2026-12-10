namespace AndRod.Flangr.Web.Plugins;

public enum PluginState
{
    Running,
    Skipped,
    Failed,
}

/// <summary>One folder (or stray file) of the plugins folder and what became of it.</summary>
/// <param name="Folder">The folder name, or the file name of a DLL lying straight in the plugins folder.</param>
/// <param name="Name">The plugin's own name; null when it could not be read.</param>
/// <param name="BuiltFor">The version of the plugin contracts it was built against; null when unknown.</param>
/// <param name="Problem">Why it is skipped or failed; null while it runs.</param>
public sealed record PluginEntry(string Folder, string? Name, Version? BuiltFor, PluginState State, string? Problem);
