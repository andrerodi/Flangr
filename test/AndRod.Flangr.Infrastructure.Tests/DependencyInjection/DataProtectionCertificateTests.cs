using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.DependencyInjection;

public sealed class DataProtectionCertificateTests : IDisposable
{
    private const string SECRET = "s3cret-Pa55word";

    private readonly KeyStorageTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private string MissingCertificatePath => Path.Combine(_env.Root, "etc", "dp-cert.pfx");

    private DataProtectionKeyOptions FileSystem(string certificatePath, string? password = null) =>
        new()
        {
            Storage = KeyStorageKind.FileSystem,
            KeyDirectory = _env.KeyDirectory,
            Protection = KeyProtectionKind.Certificate,
            Certificate = new CertificateFileOptions { Path = certificatePath, Password = password },
        };

    private DataProtectionKeyOptions Sqlite(string certificatePath) =>
        new()
        {
            Storage = KeyStorageKind.Sqlite,
            SqliteConnectionString = $"Data Source={_env.SqliteKeyDatabase}",
            Protection = KeyProtectionKind.Certificate,
            Certificate = new CertificateFileOptions { Path = certificatePath },
        };

    [Fact]
    public void Missing_WithoutKeys_IsCreatedAndProtectsKeys()
    {
        DataProtectionKeyOptions options = FileSystem(MissingCertificatePath);

        string payload;
        using (ServiceProvider first = KeyStorageTestEnvironment.BuildInstance(options))
        {
            payload = KeyStorageTestEnvironment.Protector(first).Protect(SECRET);
        }

        Assert.True(File.Exists(MissingCertificatePath));
        using X509Certificate2 created = X509CertificateLoader.LoadPkcs12FromFile(MissingCertificatePath, null);
        Assert.True(created.HasPrivateKey);
        Assert.All(
            Directory.GetFiles(_env.KeyDirectory, "*.xml").Select(File.ReadAllText),
            xml => Assert.Contains("encryptedSecret", xml)
        );

        using ServiceProvider restarted = KeyStorageTestEnvironment.BuildInstance(options);
        Assert.Equal(SECRET, KeyStorageTestEnvironment.Protector(restarted).Unprotect(payload));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Missing_WithoutKeys_IsReadableOnlyByOwner()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes only.");

        using ServiceProvider _ = KeyStorageTestEnvironment.BuildInstance(FileSystem(MissingCertificatePath));

        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite,
            File.GetUnixFileMode(MissingCertificatePath)
        );
    }

    [Fact]
    public void Missing_WithPassword_IsCreatedWithThatPassword()
    {
        using ServiceProvider _ = KeyStorageTestEnvironment.BuildInstance(
            FileSystem(MissingCertificatePath, "pfx-password")
        );

        using X509Certificate2 created = X509CertificateLoader.LoadPkcs12FromFile(
            MissingCertificatePath,
            "pfx-password"
        );
        Assert.True(created.HasPrivateKey);
    }

    [Fact]
    public void Missing_WithFileSystemKeys_RefusesToStartAndCreatesNothing()
    {
        CertificateFileOptions lost = _env.CreateCertificate("lost");
        using (ServiceProvider first = KeyStorageTestEnvironment.BuildInstance(FileSystem(lost.Path, lost.Password)))
        {
            KeyStorageTestEnvironment.Protector(first).Protect(SECRET);
        }

        File.Delete(lost.Path);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            KeyStorageTestEnvironment.BuildInstance(FileSystem(lost.Path, lost.Password))
        );
        Assert.Contains($"'{lost.Path}' is missing", error.Message);
        Assert.Contains("Restore it from a backup", error.Message);
        Assert.False(File.Exists(lost.Path));
    }

    [Fact]
    public void Missing_WithSqliteKeys_RefusesToStartAndCreatesNothing()
    {
        CertificateFileOptions lost = _env.CreateCertificate("lost", password: null);
        using (ServiceProvider first = KeyStorageTestEnvironment.BuildInstance(Sqlite(lost.Path)))
        {
            KeyStorageTestEnvironment.Protector(first).Protect(SECRET);
        }

        File.Delete(lost.Path);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            KeyStorageTestEnvironment.BuildInstance(Sqlite(lost.Path))
        );
        Assert.Contains("Restore it from a backup", error.Message);
        Assert.False(File.Exists(lost.Path));
    }

    [Fact]
    public void Missing_WithEmptySqliteKeyDatabase_IsCreated()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_env.SqliteKeyDatabase)!);
        File.WriteAllBytes(_env.SqliteKeyDatabase, []);

        using ServiceProvider _ = KeyStorageTestEnvironment.BuildInstance(Sqlite(MissingCertificatePath));

        Assert.True(File.Exists(MissingCertificatePath));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Missing_InReadOnlyDirectory_RefusesToStartWithInstallHint()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes only.");
        Assert.SkipWhen(Environment.UserName == "root", "root can write anywhere.");

        string readOnly = Path.Combine(_env.Root, "readonly");
        Directory.CreateDirectory(readOnly);
        File.SetUnixFileMode(readOnly, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        string path = Path.Combine(readOnly, "dp-cert.pfx");

        try
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
                KeyStorageTestEnvironment.BuildInstance(FileSystem(path))
            );
            Assert.Contains($"could not be created at '{path}'", error.Message);
            Assert.Contains("tools/deploy/install.sh", error.Message);
        }
        finally
        {
            File.SetUnixFileMode(readOnly, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Existing_IsUsedAsIs()
    {
        CertificateFileOptions existing = _env.CreateCertificate("existing");
        byte[] before = File.ReadAllBytes(existing.Path);

        using ServiceProvider _ = KeyStorageTestEnvironment.BuildInstance(FileSystem(existing.Path, existing.Password));

        Assert.Equal(before, File.ReadAllBytes(existing.Path));
    }
}
