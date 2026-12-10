// license-gen: the vendor tool that makes the signing key pair and the customers' license files.
// See README.md. Keep the private key offline; this tool never talks to the network.

using AndRod.Flangr.Licensing;
using AndRod.Flangr.LicenseGen;
using Ardalis.Result;

const string Usage = """
    Usage:
      license-gen keys --out <folder>
      license-gen create --key <private.key> --customer <name> [--email <e>] --installation <guid>
                         --feature <name> [--feature <name> ...] --updates-until <yyyy-MM-dd>
                         --out <file.lic>

    A license unlocks its features in versions built until --updates-until, forever. An unknown --feature
    lists the available ones.
    """;

if (args.Length == 0)
{
    return Fail(Usage);
}

string[] options = args[1..];
return args[0] switch
{
    "keys" => Keys(options),
    "create" => Create(options),
    _ => Fail(Usage),
};

static int Keys(string[] options)
{
    Result<string> parsed = LicenseGenArguments.ParseKeys(options);
    if (!parsed.IsSuccess)
    {
        return FailWith(parsed);
    }

    string folder = parsed.Value;
    string privatePath = Path.Combine(folder, "private.key");
    string publicPath = Path.Combine(folder, "public.key");
    if (File.Exists(privatePath) || File.Exists(publicPath))
    {
        return Fail($"{privatePath} or {publicPath} already exists; refusing to overwrite a key.");
    }

    string passphrase = ReadPassphrase("Passphrase: ");
    if (passphrase.Length == 0)
    {
        return Fail("The passphrase must not be empty.");
    }

    if (passphrase != ReadPassphrase("Repeat passphrase: "))
    {
        return Fail("The passphrases differ.");
    }

    LicenseKeyPair pair = LicenseKeys.Generate(passphrase);
    Directory.CreateDirectory(folder);
    File.WriteAllText(privatePath, pair.EncryptedPrivateKey);
    File.WriteAllText(publicPath, pair.PublicKey);

    Console.WriteLine($"Wrote {privatePath} (keep it offline) and {publicPath}.");
    Console.WriteLine("Public key:");
    Console.WriteLine(pair.PublicKey);
    return 0;
}

static int Create(string[] options)
{
    Result<CreateArguments> parsed = LicenseGenArguments.ParseCreate(options);
    if (!parsed.IsSuccess)
    {
        return FailWith(parsed);
    }

    CreateArguments create = parsed.Value;
    if (!File.Exists(create.KeyPath))
    {
        return Fail($"Key file not found: {create.KeyPath}");
    }

    string passphrase = ReadPassphrase("Passphrase: ");
    string license;
    try
    {
        license = LicenseFile.Sign(create.Request, File.ReadAllText(create.KeyPath), passphrase);
    }
    catch (Exception ex) when (ex is not OutOfMemoryException)
    {
        return Fail("Could not sign the license; the passphrase is probably wrong.");
    }

    File.WriteAllText(create.OutPath, license);
    Console.WriteLine(
        $"Wrote {create.OutPath} for {create.Request.Customer}: {string.Join(", ", create.Request.Features)}, "
            + $"updates until {create.Request.UpdatesUntil:yyyy-MM-dd}."
    );
    return 0;
}

static string ReadPassphrase(string prompt)
{
    Console.Error.Write(prompt);
    var text = new System.Text.StringBuilder();
    while (true)
    {
        ConsoleKeyInfo key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            break;
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (text.Length > 0)
            {
                text.Length--;
            }
        }
        else if (!char.IsControl(key.KeyChar))
        {
            text.Append(key.KeyChar);
        }
    }

    Console.Error.WriteLine();
    return text.ToString();
}

static int FailWith(Ardalis.Result.IResult result) =>
    Fail(string.Join(Environment.NewLine, result.ValidationErrors.Select(e => e.ErrorMessage)));

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
