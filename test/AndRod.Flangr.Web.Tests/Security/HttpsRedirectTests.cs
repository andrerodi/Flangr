using AndRod.Flangr.Web.Testing;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AndRod.Flangr.Web.Tests.Security;

/// <summary>The application in the Production environment, where it serves HTTPS.</summary>
public sealed class HttpsRedirectTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "flangr-https-" + Guid.NewGuid().ToString("N"));

    public HttpsRedirectTests()
    {
        Directory.CreateDirectory(_folder);
    }

    private static WebApplicationFactory<Program> Production(AppFactory factory, string? certificatePath = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            if (certificatePath is not null)
            {
                builder.UseSetting("Https:CertificatePath", certificatePath);
            }
        });

    private static HttpClient NewClient(WebApplicationFactory<Program> factory, string baseAddress) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(baseAddress) });

    [Fact]
    public async Task Http_Home_RedirectsToHttps5031()
    {
        using AppFactory app = new();
        using WebApplicationFactory<Program> factory = Production(app);

        HttpResponseMessage response = await NewClient(factory, "http://localhost").GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal(new Uri("https://localhost:5031/"), response.Headers.Location);
    }

    [Fact]
    public async Task Http_Health_IsNotRedirected()
    {
        using AppFactory app = new();
        using WebApplicationFactory<Program> factory = Production(app);

        HttpResponseMessage response = await NewClient(factory, "http://localhost").GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable });
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Hsts_IsOff_WithTheGeneratedCertificate()
    {
        using AppFactory app = new();
        using WebApplicationFactory<Program> factory = Production(app);

        HttpResponseMessage response = await NewClient(factory, "https://plant.example").GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Hsts_IsOn_WithAConfiguredCertificate()
    {
        string certificate = Path.Combine(_folder, "server.pfx");
        using (RSA rsa = RSA.Create(2048))
        {
            CertificateRequest request = new("CN=plant.example", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            File.WriteAllBytes(certificate, created.Export(X509ContentType.Pfx));
        }

        using AppFactory app = new();
        using WebApplicationFactory<Program> factory = Production(app, certificate);

        HttpResponseMessage response = await NewClient(factory, "https://plant.example").GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
    }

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
