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
    /// <para>UTC rather than the tenant's midnight because the app has no timezone concept, which the
    /// report calendar documents and measures: a tenant trading 09:00-20:00 Istanbul trades 06:00-17:00
    /// UTC, so its UTC and local days hold the same fişler.</para>
    /// </remarks>
    public static DateTimeOffset AtMidnightUtc(this DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>
    /// The instant a calendar day opens for the tenant — midnight in Istanbul, the zone
    /// <see cref="TimeProviderExtensions.GetTenantToday"/> trades in.
    /// </summary>
    /// <remarks>
    /// For what happens around the clock, where <see cref="AtMidnightUtc"/>'s "a tenant's UTC and local days
    /// hold the same fişler" stops being true: an online order placed at 01:30 Istanbul is 22:30 UTC the day
    /// before, and a UTC-anchored day would file it there.
    /// </remarks>
    public static DateTimeOffset AtTenantMidnight(this DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, TimeProviderExtensions.TenantTimeZone.GetUtcOffset(local));
    }
}
