namespace AndRod.Flangr.Infrastructure.Licensing;

/// <summary>The public half of the key pair that signs licenses (made with <c>license-gen keys</c>).</summary>
/// <remarks>
/// Changing this key invalidates every license ever issued. Tests never use it: they pass a key pair of their own
/// to <see cref="LicenseVerifier"/>.
/// </remarks>
internal static class LicensePublicKey
{
    public const string Value =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEwqWua0qcKu8ENriBAT4ExcIStN4mYZfBEmwUuCtSuHsrN0CvVsisWNnfRdMcX43ILigO/bxFdPkEqcZx/Wuvxg==";
}
