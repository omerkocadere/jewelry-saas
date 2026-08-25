namespace KuyumSmart.Application.Common.Extensions;

/// <summary>
/// Extension methods for <see cref="DateTimeOffset"/>.
/// </summary>
public static class DateTimeOffsetExtensions
{
    /// <summary>
    /// The instant just past the end of this one's day — the upper bound of an inclusive day range.
    /// </summary>
    /// <remarks>
    /// <para>Every day-shaped list filter needs this and none of them may spell it differently. The
    /// client names the last day and sends its midnight; a movement posted at 14:00 on that day
    /// belongs in the range, so the comparison is <c>&lt; the next midnight</c> rather than
    /// <c>&lt;= the one sent</c>. Written as <c>&lt;=</c> against the raw bound, every such list
    /// silently drops its final day.</para>
    ///
    /// <para>The sibling of <see cref="DateOnlyExtensions.AtMidnightUtc"/>: that one opens a range
    /// from a picked day, this one closes it.</para>
    /// </remarks>
    public static DateTimeOffset EndOfDayExclusive(this DateTimeOffset instant) => instant.AddDays(1);
}
