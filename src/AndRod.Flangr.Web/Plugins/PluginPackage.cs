using System.IO.Compression;
using System.Text.RegularExpressions;
using Ardalis.Result;

namespace AndRod.Flangr.Web.Plugins;

/// <summary>
/// An uploaded plugin: a zip of its publish folder, checked and unpacked into <c>.pending/&lt;Name&gt;</c> of the
/// plugins folder, where <see cref="PendingPlugins.Apply"/> installs it at the next start.
/// </summary>
public static partial class PluginPackage
{
    /// <summary>The folder of the plugins folder that holds uploaded plugins until the next start.</summary>
    public const string PENDING_FOLDER = ".pending";

    /// <summary>The largest zip accepted: 100 MB.</summary>
    public const long MAX_UPLOAD_BYTES = 104_857_600;

    private const long MAX_UNPACKED_BYTES = 500L * 1024 * 1024;
    private const int MAX_ENTRIES = 10_000;
    private const string DEPS_SUFFIX = ".deps.json";
    private const string TOO_LARGE = "The plugin is too large unpacked.";

    [GeneratedRegex("^[A-Za-z0-9_-][A-Za-z0-9._-]*$")]
    private static partial Regex PluginName();

    /// <summary>
    /// Checks the zip and stages it; the plugin's name, or why it was refused (then nothing is written).
    /// </summary>
    public static Result<string> Stage(Stream zip, string pluginsDirectory)
    {
        ArgumentNullException.ThrowIfNull(zip);

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            return Refused("Not a valid zip file.");
        }

        using (archive)
        {
            return Stage(archive, pluginsDirectory);
        }
    }

    private static Result<string> Stage(ZipArchive archive, string pluginsDirectory)
    {
        IReadOnlyList<ZipArchiveEntry> entries;
        try
        {
            entries = archive.Entries;
        }
        catch (InvalidDataException)
        {
            return Refused("Not a valid zip file.");
        }

        // The declared sizes, summed without overflow; Unpack counts what is really written as well.
        long declared = 0;
        foreach (ZipArchiveEntry entry in entries)
        {
            declared += Math.Min(entry.Length, MAX_UNPACKED_BYTES + 1);
            if (declared > MAX_UNPACKED_BYTES)
            {
                break;
            }
        }

        if (entries.Count > MAX_ENTRIES || declared > MAX_UNPACKED_BYTES)
        {
            return Refused(TOO_LARGE);
        }

        List<(ZipArchiveEntry Entry, string Path)> files = [];
        foreach (ZipArchiveEntry entry in entries)
        {
            string path = entry.FullName.Replace('\\', '/');
            bool isLink = ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000;
            if (isLink || Path.IsPathRooted(path) || path.Contains(':') || path.Split('/').Contains(".."))
            {
                return Refused("The zip contains unsafe paths.");
            }

            files.Add((entry, path));
        }

        string? top = TopFolder(files.Select(f => f.Path).ToList());
        if (top is not null)
        {
            files = files.Select(f => (f.Entry, f.Path[(top.Length + 1)..])).ToList();
        }

        // Directory entries carry no file; they are created along with the files in them.
        files = files.Where(f => f.Path.Length > 0 && !f.Path.EndsWith('/')).ToList();

        List<string> deps = files
            .Select(f => f.Path)
            .Where(p => !p.Contains('/') && p.EndsWith(DEPS_SUFFIX, StringComparison.Ordinal))
            .ToList();
        if (deps.Count != 1)
        {
            return Refused("Expected exactly one .deps.json at the top of the zip.");
        }

        string name = deps[0][..^DEPS_SUFFIX.Length];
        if (!PluginName().IsMatch(name))
        {
            return Refused($"Invalid plugin name: {name}.");
        }

        if (!files.Any(f => f.Path == name + ".dll"))
        {
            return Refused($"No {name}.dll in the zip.");
        }

        try
        {
            Unpack(files, pluginsDirectory, name);
        }
        catch (TooLargeException)
        {
            return Refused(TOO_LARGE);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            // An unsupported compression method (LZMA, BZip2), encryption, or corrupt data.
            return Refused("The zip could not be unpacked.");
        }

        return Result.Success(name);
    }

    // The one folder every entry lies in, as zipping a folder gives; null when the files sit at the top.
    private static string? TopFolder(List<string> paths)
    {
        List<string> firsts = paths.Select(p => p.Split('/')[0]).Distinct(StringComparer.Ordinal).ToList();
        return firsts.Count == 1 && paths.All(p => p.Contains('/')) ? firsts[0] : null;
    }

    private static void Unpack(List<(ZipArchiveEntry Entry, string Path)> files, string pluginsDirectory, string name)
    {
        string pending = Path.Combine(pluginsDirectory, PENDING_FOLDER);
        string temp = Path.GetFullPath(Path.Combine(pending, ".tmp-" + Guid.NewGuid().ToString("N")));
        long written = 0;
        try
        {
            Directory.CreateDirectory(temp);
            foreach ((ZipArchiveEntry entry, string path) in files)
            {
                string target = Path.GetFullPath(Path.Combine(temp, path));
                if (!target.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("A zip entry points outside the plugin's folder.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                written += Extract(entry, target, MAX_UNPACKED_BYTES - written);
            }

            // An earlier upload of the plugin is renamed aside first, so the swap never leaves a half-deleted copy.
            string staged = Path.Combine(pending, name);
            string? aside = null;
            if (Directory.Exists(staged))
            {
                aside = Path.Combine(pending, ".del-" + Guid.NewGuid().ToString("N"));
                Directory.Move(staged, aside);
            }

            Directory.Move(temp, staged);
            if (aside is not null)
            {
                PendingPlugins.TryDelete(aside);
            }
        }
        catch
        {
            PendingPlugins.TryDelete(temp);
            throw;
        }
    }

    // Copies one entry, counting the bytes really written: a stored entry can hold more than its declared length.
    private static long Extract(ZipArchiveEntry entry, string target, long budget)
    {
        long limit = Math.Min(entry.Length, budget);
        using Stream source = entry.Open();
        using FileStream file = new(target, FileMode.CreateNew, FileAccess.Write);
        byte[] buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new TooLargeException();
            }

            file.Write(buffer, 0, read);
        }

        return total;
    }

    private sealed class TooLargeException : Exception;

    private static Result<string> Refused(string reason) =>
        Result.Invalid(new ValidationError { ErrorMessage = reason });
}
