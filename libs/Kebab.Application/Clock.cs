using System.Globalization;

namespace Kebab.Application;

/// <summary>
/// The one timestamp format kebab stores and publishes. Invariant culture is
/// load-bearing: a locale that swaps separators would corrupt the ordinal
/// ordering every store sorts by.
/// </summary>
public static class Clock
{
    public const string Format = "yyyy-MM-ddTHH:mm:ss.fffZ";

    public static string Now() => DateTime.UtcNow.ToString(Format, CultureInfo.InvariantCulture);

    /// <summary>Back to an instant, for the few places that do arithmetic on one.</summary>
    public static DateTimeOffset Parse(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
}
