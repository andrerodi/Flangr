using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AndRod.Flangr.Web.Security;

/// <summary>The certificate Kestrel serves HTTPS with outside Development.</summary>
public static class HttpsCertificate
{
    public const string SELF_SIGNED_FILE_NAME = "https-selfsigned.pfx";

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(365 * 5);
    private static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);

    /// <summary>
    /// The configured PFX when <see cref="HttpsOptions.CertificatePath"/> is set; otherwise the self-signed
    /// certificate in <paramref name="dataDirectory"/>, created on the first start and again when it expires within
    /// 30 days.
    /// </summary>
    public static (X509Certificate2 Certificate, bool IsSelfSigned) Load(HttpsOptions options, string dataDirectory, TimeProvider time)
    {
        if (!string.IsNullOrWhiteSpace(options.CertificatePath))
        {
            string path = Path.GetFullPath(options.CertificatePath);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"The HTTPS certificate '{path}' (Https:CertificatePath) does not exist.", path);
            }

            return (X509CertificateLoader.LoadPkcs12FromFile(path, options.CertificatePassword), false);
        }

        string selfSigned = Path.Combine(dataDirectory, SELF_SIGNED_FILE_NAME);
        if (File.Exists(selfSigned))
        {
            X509Certificate2 existing = X509CertificateLoader.LoadPkcs12FromFile(selfSigned, null);
            if (existing.NotAfter.ToUniversalTime() - time.GetUtcNow().UtcDateTime > RenewBefore)
            {
                return (existing, true);
            }

            existing.Dispose();
        }

        Directory.CreateDirectory(dataDirectory);
        Write(selfSigned, CreateSelfSigned(time.GetUtcNow()));
        return (X509CertificateLoader.LoadPkcs12FromFile(selfSigned, null), true);
    }

    private static byte[] CreateSelfSigned(DateTimeOffset now)
    {
        string host = Dns.GetHostName();
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName(host);
        names.AddDnsName("localhost");
        foreach (IPAddress address in LocalIPv4Addresses())
        {
            names.AddIpAddress(address);
        }

        using RSA rsa = RSA.Create(2048);
        CertificateRequest request = new($"CN={host}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true)
        );
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1", "Server Authentication")], false)
        );

        using X509Certificate2 created = request.CreateSelfSigned(now.AddMinutes(-5), now + Lifetime);
        return created.Export(X509ContentType.Pfx);
    }

    // The non-loopback IPv4 addresses of the interfaces that are up, so browsing by IP matches the certificate.
    private static IEnumerable<IPAddress> LocalIPv4Addresses() =>
        NetworkInterface
            .GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            .Distinct();

    private static void Write(string path, byte[] pfx)
    {
        // UnixCreateMode only applies to new files, so the old certificate is removed first.
        File.Delete(path);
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
