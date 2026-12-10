namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>Whether the sources of a kind may be read and edited, and if not, why.</summary>
/// <param name="IsOn">Whether the kind works, e.g. its license allows it.</param>
/// <param name="Reason">Why it does not, shown to users; <c>null</c> while it is on.</param>
public sealed record DataSourceKindState(bool IsOn, string? Reason)
{
    /// <summary>The kind works.</summary>
    public static DataSourceKindState On { get; } = new(true, null);
}
