using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text;
using AndRod.Flangr.Web.Plugins;
using AndRod.Flangr.Web.Testing;
using Ardalis.Result;

namespace AndRod.Flangr.Web.Tests.Plugins;

public sealed class PluginPackageTests : IDisposable
{
    private readonly PluginFolders _plugins = new();

    public void Dispose() => _plugins.Dispose();

    private string Pending => Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER);

    private static MemoryStream Zip(params (string Name, int ExternalAttributes)[] entries)
    {
        MemoryStream stream = new();
        using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, int attributes) in entries)
            {
                ZipArchiveEntry entry = zip.CreateEntry(name);
                if (attributes != 0)
                {
                    entry.ExternalAttributes = attributes;
                }

                using StreamWriter writer = new(entry.Open());
                writer.Write("x");
            }
        }

        stream.Position = 0;
        return stream;
    }

    // A zip written by hand, so an entry can declare a size and compression method other than its real ones.
    private static MemoryStream RawZip(params (string Name, byte[] Data, uint DeclaredLength, ushort Method)[] entries)
    {
        MemoryStream stream = new();
        BinaryWriter w = new(stream);
        List<(string Name, byte[] Data, uint DeclaredLength, ushort Method, uint Crc, uint Offset)> written = [];
        foreach ((string name, byte[] data, uint declared, ushort method) in entries)
        {
            uint crc = Crc32(data);
            written.Add((name, data, declared, method, crc, (uint)stream.Position));
            w.Write(0x04034b50u);
            w.Write((ushort)20);
            w.Write((ushort)0);
            w.Write(method);
            w.Write(0u);
            w.Write(crc);
            w.Write((uint)data.Length);
            w.Write(declared);
            w.Write((ushort)Encoding.UTF8.GetByteCount(name));
            w.Write((ushort)0);
            w.Write(Encoding.UTF8.GetBytes(name));
            w.Write(data);
        }

        uint directory = (uint)stream.Position;
        foreach ((string name, byte[] data, uint declared, ushort method, uint crc, uint offset) in written)
        {
            w.Write(0x02014b50u);
            w.Write((ushort)20);
            w.Write((ushort)20);
            w.Write((ushort)0);
            w.Write(method);
            w.Write(0u);
            w.Write(crc);
            w.Write((uint)data.Length);
            w.Write(declared);
            w.Write((ushort)Encoding.UTF8.GetByteCount(name));
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write(0u);
            w.Write(offset);
            w.Write(Encoding.UTF8.GetBytes(name));
        }

        uint size = (uint)stream.Position - directory;
        w.Write(0x06054b50u);
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write((ushort)written.Count);
        w.Write((ushort)written.Count);
        w.Write(size);
        w.Write(directory);
        w.Write((ushort)0);
        w.Flush();
        stream.Position = 0;
        return stream;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    private static (string, byte[], uint, ushort) Honest(string name) => (name, [120], 1, 0);

    private static MemoryStream Zip(params string[] names) => Zip(names.Select(n => (n, 0)).ToArray());

    private Result<string> Stage(MemoryStream zip) => PluginPackage.Stage(zip, _plugins.Root);

    private void AssertRefused(Result<string> result, string message)
    {
        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal(message, Assert.Single(result.ValidationErrors).ErrorMessage);
        Assert.True(!Directory.Exists(Pending) || !Directory.EnumerateFileSystemEntries(Pending).Any());
    }

    [Fact]
    public void Stage_FlatZip_StagesUnderPending()
    {
        Result<string> result = Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Acme.Extra", result.Value);
        Assert.True(File.Exists(Path.Combine(Pending, "Acme.Extra", "Acme.Extra.dll")));
    }

    [Fact]
    public void Stage_StripsSingleTopFolder()
    {
        Result<string> result = Stage(Zip("out/Acme.Extra.dll", "out/Acme.Extra.deps.json", "out/de/x.resources.dll"));

        Assert.Equal("Acme.Extra", result.Value);
        Assert.True(File.Exists(Path.Combine(Pending, "Acme.Extra", "Acme.Extra.dll")));
        Assert.True(File.Exists(Path.Combine(Pending, "Acme.Extra", "de", "x.resources.dll")));
    }

    [Fact]
    public void Stage_ReplacesEarlierPendingUpload()
    {
        Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json", "old.txt"));

        Result<string> result = Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json"));

        Assert.True(result.IsSuccess);
        Assert.False(File.Exists(Path.Combine(Pending, "Acme.Extra", "old.txt")));
        Assert.Single(Directory.EnumerateDirectories(Pending));
    }

    [Fact]
    public void Stage_RefusesParentPaths()
    {
        Result<string> result = Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json", "../evil.dll"));

        AssertRefused(result, "The zip contains unsafe paths.");
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_plugins.Root)!, "evil.dll")));
    }

    [Fact]
    public void Stage_RefusesRootedPaths()
    {
        AssertRefused(Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json", "/etc/evil")), "The zip contains unsafe paths.");
    }

    [Fact]
    public void Stage_RefusesSymlinkEntry()
    {
        Result<string> result = Stage(
            Zip(("Acme.Extra.dll", 0), ("Acme.Extra.deps.json", 0), ("link", unchecked((int)(0xA1FFu << 16))))
        );

        AssertRefused(result, "The zip contains unsafe paths.");
    }

    [Fact]
    public void Stage_RefusesNotAZip()
    {
        AssertRefused(Stage(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8])), "Not a valid zip file.");
    }

    [Fact]
    public void Stage_RefusesMissingDll()
    {
        AssertRefused(Stage(Zip("Acme.Extra.deps.json")), "No Acme.Extra.dll in the zip.");
    }

    [Fact]
    public void Stage_RefusesTwoDepsFiles()
    {
        AssertRefused(
            Stage(Zip("A.dll", "A.deps.json", "B.dll", "B.deps.json")),
            "Expected exactly one .deps.json at the top of the zip."
        );
    }

    [Fact]
    public void Stage_RefusesBadName()
    {
        AssertRefused(Stage(Zip(".hidden.dll", ".hidden.deps.json")), "Invalid plugin name: .hidden.");
    }

    // A stored entry that declares 1 byte but holds 1 MB. Up to .NET 10.0.15 the entry stream returns all of it and
    // the unpacker refuses the zip; from 10.0.16 the stream itself stops at the declared length. Either way, no
    // more than the declared size may reach the disk.
    [Fact]
    public void Stage_NeverUnpacksMoreThanAnEntryDeclares()
    {
        MemoryStream zip = RawZip(
            Honest("Acme.Extra.dll"),
            Honest("Acme.Extra.deps.json"),
            ("big.bin", new byte[1024 * 1024], 1, 0)
        );

        Result<string> result = Stage(zip);

        if (result.IsSuccess)
        {
            Assert.True(new FileInfo(Path.Combine(Pending, "Acme.Extra", "big.bin")).Length <= 1);
        }
        else
        {
            AssertRefused(result, "The plugin is too large unpacked.");
        }
    }

    [Fact]
    public void Stage_RefusesUnsupportedCompression()
    {
        MemoryStream zip = RawZip(Honest("Acme.Extra.dll"), Honest("Acme.Extra.deps.json"), ("x.bin", [1, 2, 3], 3, 12));

        AssertRefused(Stage(zip), "The zip could not be unpacked.");
    }

    [Fact]
    [UnsupportedOSPlatform("windows")] // and skipped there
    public void Stage_ReplacesPendingUploadThatCannotBeDeleted()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are a Unix test.");
        Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json", "locked/old.txt"));
        string locked = Path.Combine(Pending, "Acme.Extra", "locked");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Result<string> result = Stage(Zip("Acme.Extra.dll", "Acme.Extra.deps.json"));

            Assert.True(result.IsSuccess);
            Assert.False(Directory.Exists(Path.Combine(Pending, "Acme.Extra", "locked")));
            Assert.True(File.Exists(Path.Combine(Pending, "Acme.Extra", "Acme.Extra.dll")));
        }
        finally
        {
            foreach (string folder in Directory.EnumerateDirectories(Pending, "locked", SearchOption.AllDirectories))
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }
}
