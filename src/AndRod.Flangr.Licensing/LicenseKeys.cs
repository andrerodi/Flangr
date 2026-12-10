using Standard.Licensing.Security.Cryptography;

namespace AndRod.Flangr.Licensing;

public sealed record LicenseKeyPair(string EncryptedPrivateKey, string PublicKey);

public static class LicenseKeys
{
    /// <summary>Makes a new signing key pair; the private key is encrypted with <paramref name="passphrase"/>.</summary>
    public static LicenseKeyPair Generate(string passphrase)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        KeyPair pair = KeyGenerator.Create().GenerateKeyPair();
        return new LicenseKeyPair(pair.ToEncryptedPrivateKeyString(passphrase), pair.ToPublicKeyString());
    }
}
