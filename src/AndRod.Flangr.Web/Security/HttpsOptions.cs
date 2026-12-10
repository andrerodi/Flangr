namespace AndRod.Flangr.Web.Security;

/// <summary>The HTTPS certificate and port the application serves outside Development.</summary>
public sealed class HttpsOptions
{
    public const string SECTION_NAME = "Https";

    /// <summary>A PFX file to serve; without it, a self-signed certificate is created in the data folder.</summary>
    public string? CertificatePath { get; set; }

    /// <summary>The password of <see cref="CertificatePath"/>, if it has one.</summary>
    public string? CertificatePassword { get; set; }

    /// <summary>The HTTPS port plain HTTP requests are redirected to.</summary>
    public int Port { get; set; } = 5031;

    /// <summary>The addresses of reverse proxies whose <c>X-Forwarded-For</c>/<c>-Proto</c> headers are trusted.</summary>
    public string[]? KnownProxies { get; set; }
}
