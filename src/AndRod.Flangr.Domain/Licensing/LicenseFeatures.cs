namespace AndRod.Flangr.Domain.Licensing;

/// <summary>A Pro feature a license can unlock.</summary>
/// <param name="Name">The name written into license files.</param>
/// <param name="Available">Whether the feature exists yet; one that does not cannot be licensed.</param>
public sealed record LicenseFeatureInfo(string Name, string DisplayName, bool Available);

/// <summary>The Pro features a license can unlock.</summary>
public static class LicenseFeatures
{
    public const string EnterpriseSignIn = "EnterpriseSignIn";
    public const string Audit = "Audit";
    public const string S7Plus = "S7Plus";

    public static IReadOnlyList<LicenseFeatureInfo> All { get; } =
    [
        new(EnterpriseSignIn, "Enterprise sign-in (Active Directory and SSO)", Available: true),
        new(Audit, "Audit trail", Available: false),
        new(S7Plus, "Siemens S7comm-Plus", Available: true),
    ];

    /// <summary>The catalog entry of <paramref name="name"/> (ignoring case), or <c>null</c> for an unknown one.</summary>
    public static LicenseFeatureInfo? Find(string name) =>
        All.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The display name of <paramref name="name"/>; the name itself for an unknown feature.</summary>
    public static string DisplayNameOf(string name) => Find(name)?.DisplayName ?? name;

    /// <summary>A set of feature names that ignores case; empty for <c>null</c>.</summary>
    public static IReadOnlySet<string> ToSet(IEnumerable<string>? names) =>
        new HashSet<string>(names ?? [], StringComparer.OrdinalIgnoreCase);
}
