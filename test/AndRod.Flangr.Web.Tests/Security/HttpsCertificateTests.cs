using AndRod.Flangr.Web.Testing;
using System.Security.Cryptography.X509Certificates;
using AndRod.Flangr.Web.Security;

namespace AndRod.Flangr.Web.Tests.Security;

public sealed class HttpsCertificateTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "flangr-https-" + Guid.NewGuid().ToString("N"));

    public HttpsCertificateTests()
    {
        Directory.CreateDirectory(_folder);
    }

    [Fact]
    public void Load_NoConfig_CreatesSelfSigned_ThenReusesIt()
    {
        (X509Certificate2 first, bool firstSelfSigned) = HttpsCertificate.Load(new HttpsOptions(), _folder, TimeProvider.System);
        using X509Certificate2 created = first;
        (X509Certificate2 second, bool secondSelfSigned) = HttpsCertificate.Load(new HttpsOptions(), _folder, TimeProvider.System);
        using X509Certificate2 reused = second;

        Assert.True(firstSelfSigned);
        Assert.True(secondSelfSigned);
        Assert.True(created.HasPrivateKey);
        Assert.True(File.Exists(Path.Combine(_folder, "https-selfsigned.pfx")));
        Assert.Equal(created.Thumbprint, reused.Thumbprint);
        Assert.Contains("localhost", created.GetNameInfo(X509NameType.DnsName, false) + SubjectAlternativeNames(created));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(_folder, "https-selfsigned.pfx"))
            );
        }
    }

    [Fact]
    public void Load_NearExpiry_Regenerates()
    {
        ShiftedTimeProvider time = new();
        (X509Certificate2 first, _) = HttpsCertificate.Load(new HttpsOptions(), _folder, time);
        using X509Certificate2 created = first;

        time.Advance(TimeSpan.FromDays(365 * 5 - 29));
        (X509Certificate2 second, bool selfSigned) = HttpsCertificate.Load(new HttpsOptions(), _folder, time);
        using X509Certificate2 renewed = second;

        Assert.True(selfSigned);
        Assert.NotEqual(created.Thumbprint, renewed.Thumbprint);
        Assert.True(renewed.NotAfter.ToUniversalTime() > time.GetUtcNow().UtcDateTime.AddDays(30));
    }

    [Fact]
    public void Load_ConfiguredMissingFile_Throws()
    {
        string missing = Path.Combine(_folder, "nope.pfx");

        Exception error = Assert.ThrowsAny<Exception>(() =>
            HttpsCertificate.Load(new HttpsOptions { CertificatePath = missing }, _folder, TimeProvider.System)
        );

        Assert.Contains(missing, error.Message);
        Assert.False(File.Exists(Path.Combine(_folder, "https-selfsigned.pfx")));
    }

    private static string SubjectAlternativeNames(X509Certificate2 certificate) =>
        string.Join(
            ";",
            certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().SelectMany(e => e.EnumerateDnsNames())
        );

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is harmless.
        }
    }
}
