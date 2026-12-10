using System.Text;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Licensing;
using Ardalis.Result;

namespace AndRod.Flangr.LicenseGen.App;

/// <summary>What a key folder holds.</summary>
public sealed record KeyFolderState(bool HasPrivateKey, string? PublicKey);

/// <summary>A signed license, ready to be saved as <see cref="FileName"/>.</summary>
public sealed record IssuedLicense(
    string FileName,
    string Text,
    string Customer,
    DateOnly UpdatesUntil,
    IReadOnlySet<string> Features
);

/// <summary>Makes the key pair and the customers' license files. Never uses the network.</summary>
public sealed class LicenseDesk(Func<DateOnly> today)
{
    public const string PrivateKeyFile = "private.key";
    public const string PublicKeyFile = "public.key";

    private readonly IssueFormValidator _validator = new(today);

    public IssueFormValidator Validator => _validator;

    public KeyFolderState Inspect(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return new KeyFolderState(false, null);
        }

        string publicPath = Path.Combine(folder, PublicKeyFile);
        return new KeyFolderState(
            File.Exists(Path.Combine(folder, PrivateKeyFile)),
            File.Exists(publicPath) ? File.ReadAllText(publicPath).Trim() : null
        );
    }

    /// <summary>Makes a new key pair in <paramref name="folder"/>; never overwrites one. Returns the public key.</summary>
    public Result<string> MakeKeys(string folder, string passphrase, string repeat)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return Invalid<string>("Folder", "Choose the folder for the keys.");
        }

        if (string.IsNullOrEmpty(passphrase))
        {
            return Invalid<string>("Passphrase", "The passphrase must not be empty.");
        }

        if (passphrase != repeat)
        {
            return Invalid<string>("Repeat", "The passphrases differ.");
        }

        string privatePath = Path.Combine(folder, PrivateKeyFile);
        string publicPath = Path.Combine(folder, PublicKeyFile);
        if (File.Exists(privatePath) || File.Exists(publicPath))
        {
            return Invalid<string>("Folder", "This folder already has keys; they are never overwritten.");
        }

        LicenseKeyPair pair = LicenseKeys.Generate(passphrase);
        Directory.CreateDirectory(folder);
        File.WriteAllText(privatePath, pair.EncryptedPrivateKey);
        File.WriteAllText(publicPath, pair.PublicKey);
        return pair.PublicKey;
    }

    /// <summary>Signs the license of <paramref name="form"/> with the private key in <paramref name="keyFolder"/>.</summary>
    public Result<IssuedLicense> Issue(IssueForm form, string keyFolder)
    {
        ArgumentNullException.ThrowIfNull(form);

        var checkedForm = _validator.Validate(form);
        if (!checkedForm.IsValid)
        {
            return Result<IssuedLicense>.Invalid(
                checkedForm.Errors.Select(e => new ValidationError(e.PropertyName, e.ErrorMessage)).ToList()
            );
        }

        string privatePath = Path.Combine(keyFolder ?? "", PrivateKeyFile);
        if (string.IsNullOrWhiteSpace(keyFolder) || !File.Exists(privatePath))
        {
            return Invalid<IssuedLicense>("KeyFolder", "There is no private.key in the key folder.");
        }

        var updatesUntil = DateOnly.FromDateTime(form.UpdatesUntil!.Value);
        // The catalog's spelling of each feature, in catalog order.
        IReadOnlySet<string> features = LicenseFeatures.ToSet(
            LicenseFeatures
                .All.Where(f => form.Features.Contains(f.Name, StringComparer.OrdinalIgnoreCase))
                .Select(f => f.Name)
        );
        string customer = form.Customer.Trim();
        var request = new LicenseRequest(
            customer,
            string.IsNullOrWhiteSpace(form.Email) ? null : form.Email.Trim(),
            Guid.Parse(form.InstallationId.Trim()),
            updatesUntil,
            [.. features]
        );

        string text;
        try
        {
            text = LicenseFile.Sign(request, File.ReadAllText(privatePath), form.Passphrase);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Invalid<IssuedLicense>(
                nameof(IssueForm.Passphrase),
                "Could not sign the license; the passphrase is probably wrong."
            );
        }

        return new IssuedLicense(FileNameFor(customer, updatesUntil), text, customer, updatesUntil, features);
    }

    /// <summary>A file name like <c>acme-gmbh-2027-12-31.lic</c>: lower-case letters and digits only.</summary>
    public static string FileNameFor(string customer, DateOnly updatesUntil)
    {
        var name = new StringBuilder();
        foreach (char c in customer.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                name.Append(c);
            }
            else if (name.Length > 0 && name[^1] != '-')
            {
                name.Append('-');
            }
        }

        string slug = name.ToString().Trim('-');
        return $"{(slug.Length == 0 ? "license" : slug)}-{updatesUntil:yyyy-MM-dd}.lic";
    }

    private static Result<T> Invalid<T>(string identifier, string message) =>
        Result<T>.Invalid(new ValidationError(identifier, message));
}
