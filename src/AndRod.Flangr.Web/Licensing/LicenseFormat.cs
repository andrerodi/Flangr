using System.Globalization;

namespace AndRod.Flangr.Web.Licensing;

/// <summary>How license dates are written on the license page.</summary>
public static class LicenseFormat
{
    /// <summary>A day as <c>yyyy-MM-dd</c>, as the vendor writes it.</summary>
    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A day as on the license page: <c>31 Dec 2027</c>.</summary>
    public static string LongDay(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
