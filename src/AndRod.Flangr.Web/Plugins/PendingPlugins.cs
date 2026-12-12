namespace AndRod.Flangr.Web.Plugins;

/// <summary>The plugins folder, for the pages that install plugins into it.</summary>
public sealed record PluginDirectory(string Path);

/// <summary>An uploaded plugin moved into place at start, or why it could not be.</summary>
public sealed record PendingInstall(string Name, string? Problem);

/// <summary>
/// Uploaded plugins wait in <c>.pending</c> of the plugins folder; at the next start, before any plugin loads, each
/// replaces the plugin of its name, so the files of a running plugin are never overwritten.
/// </summary>
public static class PendingPlugins
{
    /// <summary>Installs every pending plugin; one that cannot be moved stays pending, the old one kept.</summary>
    public static IReadOnlyList<PendingInstall> Apply(string pluginsDirectory)
    {
        string pending = Path.Combine(pluginsDirectory, PluginPackage.PENDING_FOLDER);
        List<PendingInstall> installs = [];
        try
        {
            foreach (string name in Names(pluginsDirectory))
            {
                installs.Add(Install(pluginsDirectory, pending, name));
            }

            if (!Directory.Exists(pending))
            {
                return installs;
            }

            // What an upload cut short left behind; an .old-* copy is kept, as a failed swap may need it back.
            foreach (string folder in Directory.EnumerateDirectories(pending))
            {
                string folderName = Path.GetFileName(folder);
                if (folderName.StartsWith(".tmp-", StringComparison.Ordinal) || folderName.StartsWith(".del-", StringComparison.Ordinal))
                {
                    TryDelete(folder);
                }
            }

            if (!Directory.EnumerateFileSystemEntries(pending).Any())
            {
                Directory.Delete(pending);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An unreadable .pending is one problem in the log, never a gateway that does not start.
            installs.Add(new PendingInstall(PluginPackage.PENDING_FOLDER, e.Message));
        }

        return installs;
    }

    /// <summary>Deletes a folder if it can; a leftover is retried at the next start.</summary>
    internal static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ignored when plugins load (a dot folder) and retried at the next start.
        }
    }

    /// <summary>The plugins waiting for the next start, sorted by name.</summary>
    public static IReadOnlyList<string> Names(string pluginsDirectory)
    {
        string pending = Path.Combine(pluginsDirectory, PluginPackage.PENDING_FOLDER);
        if (!Directory.Exists(pending))
        {
            return [];
        }

        return Directory
            .EnumerateDirectories(pending)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(n => !n.StartsWith('.'))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static PendingInstall Install(string pluginsDirectory, string pending, string name)
    {
        string target = Path.Combine(pluginsDirectory, name);
        string old = Path.Combine(pending, ".old-" + name);
        bool hadOld = false;
        try
        {
            if (Directory.Exists(old))
            {
                Directory.Delete(old, recursive: true);
            }

            if (Directory.Exists(target))
            {
                Directory.Move(target, old);
                hadOld = true;
            }

            Directory.Move(Path.Combine(pending, name), target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                if (hadOld && !Directory.Exists(target))
                {
                    Directory.Move(old, target);
                }
            }
            catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
            {
                return new PendingInstall(name, e.Message + " The old version stays in .pending: " + rollback.Message);
            }

            return new PendingInstall(name, e.Message);
        }

        if (hadOld)
        {
            TryDelete(old);
        }

        return new PendingInstall(name, null);
    }
}
