using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Data.Sqlite;

namespace AndRod.Flangr.Infrastructure.DependencyInjection;

/// <summary>
/// Creates the certificate that encrypts the Data Protection keys when it is missing and no keys exist yet, i.e. on
/// the first start. When keys exist, a missing certificate was lost: a new one could not decrypt those keys, so every
/// stored secret would be gone, and the app refuses to start instead.
/// </summary>
internal static class DataProtectionCertificate
{
    // Only encrypts the key ring; nothing checks its validity period, so it is long rather than renewed.
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(365 * 100);

    /// <exception cref="InvalidOperationException">
    /// The certificate is missing while keys exist, or it could not be created.
    /// </exception>
    public static void EnsureExists(DataProtectionKeyOptions options)
    {
        if (options.Protection != KeyProtectionKind.Certificate || string.IsNullOrWhiteSpace(options.Certificate?.Path))
        {
            return;
        }

        string path = Path.GetFullPath(options.Certificate.Path);
        if (File.Exists(path))
        {
            return;
        }

        if (KeysExist(options))
        {
            throw new InvalidOperationException(
                $"The data protection certificate '{path}' is missing, but keys encrypted with it exist. Restore it "
                    + "from a backup: a new certificate cannot read those keys, so every stored secret would be lost."
            );
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Write(path, Create(options.Certificate.Password));
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException(
                $"The data protection certificate could not be created at '{path}' ({e.Message}). Create it once "
                    + "as root with tools/deploy/install.sh, see tools/deploy/README.md.",
                e
            );
        }
    }

    private static bool KeysExist(DataProtectionKeyOptions options) =>
        options.Storage switch
        {
            KeyStorageKind.FileSystem => Directory.Exists(options.KeyDirectory)
                && Directory.EnumerateFiles(options.KeyDirectory, "*.xml").Any(),
            KeyStorageKind.Sqlite => SqliteKeysExist(options.SqliteConnectionString!),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Storage, null),
        };

    private static bool SqliteKeysExist(string connectionString)
    {
        SqliteConnectionStringBuilder builder = new(connectionString);
        if (!File.Exists(builder.DataSource))
        {
            return false;
        }

        builder.Mode = SqliteOpenMode.ReadOnly;
        builder.Pooling = false;
        using SqliteConnection connection = new(builder.ToString());
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'DataProtectionKeys')";
        if (Convert.ToInt64(command.ExecuteScalar()) == 0)
        {
            return false;
        }

        command.CommandText = "SELECT EXISTS (SELECT 1 FROM DataProtectionKeys)";
        return Convert.ToInt64(command.ExecuteScalar()) != 0;
    }

    private static byte[] Create(string? password)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using RSA rsa = RSA.Create(3072);
        CertificateRequest request = new(
            "CN=Flangr Data Protection",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment, true));

        using X509Certificate2 created = request.CreateSelfSigned(now.AddMinutes(-5), now + Lifetime);
        return created.Export(X509ContentType.Pfx, password);
    }

    private static void Write(string path, byte[] pfx)
    {
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            // Set at creation, so the private key is never readable by others, not even briefly.
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using FileStream file = new(path, options);
        file.Write(pfx);
    }
}
