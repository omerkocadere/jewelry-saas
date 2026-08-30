using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>A validated rate value with the feed that supplied it.</summary>
/// <param name="Price">Validated <c>BuyingPrice</c> in the currency determined by the query context.</param>
/// <param name="Source">The feed this came from.</param>
/// <remarks>
/// Unavailability is signalled by the outer nullable — when you hold a <see cref="MetalRate"/>, both
/// fields are populated.
/// </remarks>
public sealed record MetalRate(decimal Price, Provider Source);

/// <summary>
/// Metal gram rates returned by <see cref="IExchangeRateService.GetMetalRatesAsync"/>, denominated in
/// the <see cref="DisplayCurrency"/> the caller asked for (e.g. <c>HAS_USD</c> for
/// <see cref="DisplayCurrency.USD"/>).
/// </summary>
public sealed record MetalRatesResult(MetalRate? Gold, MetalRate? Silver);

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
/// not re-fine has no fineness to apply — a minted coin, a 24-karat bar — and there the market's two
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
