using System.Globalization;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Licensing;
using Ardalis.Result;

namespace AndRod.Flangr.LicenseGen;

internal sealed record CreateArguments(LicenseRequest Request, string KeyPath, string OutPath);

internal static class LicenseGenArguments
{
    private const string Feature = "--feature";

    private static readonly string[] Required = ["--key", "--customer", "--installation", "--updates-until", "--out"];

    private static readonly string[] Known = [.. Required, "--email", Feature];

    /// <summary>Parses the options of <c>license-gen create</c> (everything after the command name).</summary>
    public static Result<CreateArguments> ParseCreate(string[] args)
    {
        var errors = new List<ValidationError>();
        var features = new List<string>();
        Dictionary<string, string> options = ReadOptions(args, errors, features: features);

        foreach (string name in Required.Where(r => !options.ContainsKey(r)))
        {
            errors.Add(new ValidationError(name, $"{name} is required."));
        }

        if (features.Count == 0)
        {
            errors.Add(new ValidationError(Feature, $"{Feature} is required."));
        }

        if (errors.Count > 0)
        {
            return Result<CreateArguments>.Invalid(errors);
        }

        if (!Guid.TryParse(options["--installation"], out Guid installation))
        {
            errors.Add(new ValidationError("--installation", "--installation must be a GUID."));
        }

        if (
            !DateOnly.TryParseExact(
                options["--updates-until"],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly updatesUntil
            )
        )
        {
            errors.Add(new ValidationError("--updates-until", "--updates-until must be a date as yyyy-MM-dd."));
        }

        List<string> licensed = ParseFeatures(features, errors);

        if (errors.Count > 0)
        {
            return Result<CreateArguments>.Invalid(errors);
        }

        options.TryGetValue("--email", out string? email);
        var request = new LicenseRequest(
            options["--customer"],
            string.IsNullOrWhiteSpace(email) ? null : email,
            installation,
            updatesUntil,
            licensed
        );

        return new CreateArguments(request, options["--key"], options["--out"]);
    }

    /// <summary>
    /// Matches each name to an available feature, ignoring case, and returns the catalog's spelling of each once.
    /// </summary>
    private static List<string> ParseFeatures(List<string> names, List<ValidationError> errors)
    {
        var licensed = new List<string>();
        foreach (string name in names)
        {
            if (LicenseFeatures.Find(name) is not { Available: true } feature)
            {
                string available = string.Join(", ", LicenseFeatures.All.Where(f => f.Available).Select(f => f.Name));
                errors.Add(
                    new ValidationError(Feature, $"Unknown or unavailable feature '{name}'. Available: {available}.")
                );
            }
            else if (!licensed.Contains(feature.Name))
            {
                licensed.Add(feature.Name);
            }
        }

        return licensed;
    }

    /// <summary>Reads the <c>--out</c> folder of <c>license-gen keys</c>.</summary>
    public static Result<string> ParseKeys(string[] args)
    {
        var errors = new List<ValidationError>();
        Dictionary<string, string> options = ReadOptions(args, errors, ["--out"]);

        if (!options.TryGetValue("--out", out string? folder))
        {
            errors.Add(new ValidationError("--out", "--out is required."));
        }

        return errors.Count > 0 ? Result<string>.Invalid(errors) : folder!;
    }

    /// <param name="features">Collects the values of the repeatable <c>--feature</c> option.</param>
    private static Dictionary<string, string> ReadOptions(
        string[] args,
        List<ValidationError> errors,
        string[]? known = null,
        List<string>? features = null
    )
    {
        known ??= Known;
        var options = new Dictionary<string, string>();

        for (int i = 0; i < args.Length; i += 2)
        {
            string name = args[i];
            if (!known.Contains(name))
            {
                errors.Add(new ValidationError(name, $"Unknown option {name}."));
            }
            else if (i + 1 >= args.Length)
            {
                errors.Add(new ValidationError(name, $"{name} needs a value."));
            }
            else if (name == Feature && features is not null)
            {
                features.Add(args[i + 1]);
            }
            else
            {
                options[name] = args[i + 1];
            }
        }

        return options;
    }
}
