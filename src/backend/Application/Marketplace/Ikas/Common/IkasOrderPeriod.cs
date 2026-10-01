namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>Orders placed in [<see cref="From"/>, <see cref="To"/>) — the instants a span of the shop's days opens and closes at.</summary>
public sealed record IkasOrderPeriod(DateTimeOffset From, DateTimeOffset To)
{
    /// <summary>
    /// The shop's days <paramref name="first"/> to <paramref name="last"/>, both included: [first, last + 1) at Istanbul
    /// midnight. The shop's days, not UTC's — online orders arrive around the clock, and one placed at 01:30 Istanbul
    /// belongs to the day the owner picked, not the day before.
    /// </summary>
    public static IkasOrderPeriod OfShopDays(DateOnly first, DateOnly last) =>
        new(first.AtShopMidnight(), last.AddDays(1).AtShopMidnight());
}
