using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AndRod.Flangr.Web.Testing;

/// <summary>
/// The whole web application on a temporary folder: its own SQLite database, Data Protection key ring and OPC UA
/// PKI folder, so tests never touch the developer's data.
/// </summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "flangr-tests-" + Guid.NewGuid().ToString("N"));

    public AppFactory()
    {
        Directory.CreateDirectory(_folder);
    }

    /// <summary>The SQLite file of the application.</summary>
    public string DatabasePath => Path.Combine(_folder, "flangr.db");

    /// <summary>The clock of the application; tests move it forward to age sessions.</summary>
    public ShiftedTimeProvider Time { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        string certificate = Path.Combine(_folder, "dp-cert.pfx");
        using (RSA rsa = RSA.Create(2048))
        {
            CertificateRequest request = new("CN=flangr-tests", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            File.WriteAllBytes(certificate, created.Export(X509ContentType.Pfx));
        }

        // UseSetting, not ConfigureAppConfiguration: Program reads these before the host is built.
        builder.UseEnvironment("Testing");
        // Each test client can give itself an address, so the sign-in throttle of one test never limits another.
        builder.ConfigureServices(services =>
        {
            services.AddTransient<IStartupFilter, ClientIpFilter>();
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
        builder.UseSetting("ConnectionStrings:App", $"Data Source={DatabasePath}");
        builder.UseSetting("DataProtection:Storage", "FileSystem");
        builder.UseSetting("DataProtection:KeyDirectory", Path.Combine(_folder, "dp-keys"));
        builder.UseSetting("DataProtection:Protection", "Certificate");
        builder.UseSetting("DataProtection:Certificate:Path", certificate);
        builder.UseSetting("DataProtection:SqliteConnectionString", null);
        builder.UseSetting("OpcUa:PkiRoot", Path.Combine(_folder, "pki"));
        // Never created, so a developer's plugins are never loaded.
        builder.UseSetting("Plugins:Directory", Path.Combine(_folder, "plugins"));
    }

    /// <summary>Sets the remote address of a request from the <see cref="CLIENT_IP_HEADER"/> header.</summary>
    private sealed class ClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(
                    (context, nextMiddleware) =>
                    {
                        if (context.Request.Headers[CLIENT_IP_HEADER].FirstOrDefault() is { } ip)
                        {
                            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ip);
                        }

                        return nextMiddleware(context);
                    }
                );
                next(app);
            };
    }

    public const string CLIENT_IP_HEADER = "X-Test-Client-Ip";

    /// <summary>Creates a local account the way the application does.</summary>
    public async Task CreateLocalUserAsync(string name, string password, Role role)
    {
        using IServiceScope scope = Services.CreateScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
        LocalUser user = new()
        {
            UserName = name,
            DisplayName = name + " Display",
            Role = role,
        };
        IdentityResult result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the local user: " + string.Join("; ", result.Errors.Select(e => e.Code))
            );
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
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
}
