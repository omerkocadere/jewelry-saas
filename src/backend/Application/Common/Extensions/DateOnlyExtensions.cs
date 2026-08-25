namespace KuyumSmart.Application.Common.Extensions;

/// <summary>
/// Extension methods for <see cref="DateOnly"/>.
/// </summary>
public static class DateOnlyExtensions
{
    /// <summary>
    /// The instant a calendar day opens, anchored to midnight UTC.
    /// </summary>
    /// <remarks>
    /// <para>The bridge every day-shaped filter needs: the caller picks a day, the column stores an
    /// instant, and the boundary between them has to be written down once rather than inferred.
    /// Explicit <see cref="TimeSpan.Zero"/> — an anchor taken from the server's or the browser's clock
    /// moves with it, and a range that means something different on two machines is not a range.</para>
    ///
    /// <para>UTC rather than the shop's midnight because the app has no timezone concept, which the
    /// report calendar documents and measures: a shop trading 09:00-20:00 Istanbul trades 06:00-17:00
    /// UTC, so its UTC and local days hold the same fişler.</para>
    /// </remarks>
    public static DateTimeOffset AtMidnightUtc(this DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
