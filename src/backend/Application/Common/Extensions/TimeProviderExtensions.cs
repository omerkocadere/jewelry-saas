namespace KuyumSmart.Application.Common.Extensions;

/// <summary>
/// Extension methods for <see cref="TimeProvider"/>.
/// </summary>
public static class TimeProviderExtensions
{
    /// <summary>The shops' own time zone — see <see cref="GetShopToday"/>. Shared with <see cref="DateOnlyExtensions.AtShopMidnight"/>.</summary>
    internal static readonly TimeZoneInfo ShopTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /// <summary>
    /// Returns today's UTC date as <see cref="DateOnly"/>.
    /// Equivalent to <c>DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)</c>.
    /// </summary>
    public static DateOnly GetUtcToday(this TimeProvider timeProvider) =>
        DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>
    /// The day the shop is trading in — the calendar date at the counter, not in UTC.
    /// </summary>
    /// <remarks>
    /// <b>Turkey's clock, because that is where every shop on this platform trades</b> (lira, Harem, the
    /// Kapalıçarşı day). UTC would roll a shop's day over at 03:00, so a figure set for "today" would
    /// still be in force for the first three hours of tomorrow. The one place to change the day a shop
    /// lives in, the day tenants gain a time zone of their own.
    /// </remarks>
    public static DateOnly GetShopToday(this TimeProvider timeProvider) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), ShopTimeZone).DateTime);

    /// <summary>The same instant on the shop's clock — what a document the shop issues prints as its time.</summary>
    public static DateTimeOffset AtShop(this DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, ShopTimeZone);

    /// <summary>The shop's calendar day an instant falls on — an order placed at 01:30 Istanbul is that day's, not UTC's day before.</summary>
    public static DateOnly ShopDay(this DateTimeOffset instant) => DateOnly.FromDateTime(instant.AtShop().DateTime);
}
