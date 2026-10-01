using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace KuyumSmart.Application.Common.Models;

/// <summary>A span of calendar days, both ends included — written as the ISO 8601 interval <c>2026-09-29/2026-10-01</c>.</summary>
/// <remarks>
/// <see cref="IParsable{TSelf}"/> so a minimal API binds a list of them straight off the query string
/// (<c>?Periods=…&amp;Periods=…</c>). A backwards range does not parse: it is a mistake, not an empty range, and refusing
/// it where it enters means no handler ever meets one.
/// </remarks>
public readonly record struct DayRange(DateOnly From, DateOnly To) : IParsable<DayRange>
{
    private const string DayFormat = "yyyy-MM-dd";

    public static DayRange Parse(string s, IFormatProvider? provider) =>
        TryParse(s, provider, out var range) ? range : throw new FormatException($"'{s}' is not a range of days (yyyy-MM-dd/yyyy-MM-dd).");

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out DayRange result)
    {
        result = default;
        if (s is null)
            return false;

        var slash = s.IndexOf('/');
        if (
            slash < 0
            || !DateOnly.TryParseExact(s.AsSpan(0, slash), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
            || !DateOnly.TryParseExact(s.AsSpan(slash + 1), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to)
            || to < from
        )
            return false;

        result = new DayRange(from, to);
        return true;
    }

    public override string ToString() =>
        $"{From.ToString(DayFormat, CultureInfo.InvariantCulture)}/{To.ToString(DayFormat, CultureInfo.InvariantCulture)}";
}
