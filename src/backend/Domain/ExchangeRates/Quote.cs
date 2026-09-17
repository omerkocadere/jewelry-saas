using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Both sides of a validated quote, with where and when it came from.
/// </summary>
/// <param name="Buy">The feed's bid — what the shop pays, before its own margin.</param>
/// <param name="Sell">The feed's ask — what the shop charges, before its own margin.</param>
/// <param name="Source">The feed this came from.</param>
/// <param name="AsOf">
/// When the row was written. During an outage the newest quote can be minutes old, and a seller
/// deciding whether to trust it needs to see how old.
/// </param>
/// <remarks>
/// <para><b>Both sides, unlike <see cref="MetalRate"/>.</b> Scrap needs only one, because the shop's
/// buying and selling fineness are what separate the two sides of that trade. Anything the shop does
/// not re-fine has no fineness to apply — a stamped bar, a gram of silver — and there the market's two
/// sides <i>are</i> the two sides of the trade.</para>
/// </remarks>
public sealed record Quote(decimal Buy, decimal Sell, Provider Source, DateTimeOffset AsOf)
{
    /// <summary>The side of this quote the trade reads.</summary>
    /// <remarks>
    /// The mapping is the shop's, not the feed's: when the shop <see cref="ValuationSide.Buy"/>s, it
    /// pays the bid. Every valuable priced off a two-sided quote picks its side the same way, so the
    /// rule lives here rather than being spelled out once per kind.
    /// </remarks>
    public decimal For(ValuationSide side) => side == ValuationSide.Buy ? Buy : Sell;
}
