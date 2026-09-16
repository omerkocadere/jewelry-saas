using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Models;

/// <summary>A validated rate value with the feed that supplied it.</summary>
/// <param name="Price">Validated <c>BuyingPrice</c> in the currency determined by the query context.</param>
/// <param name="Source">The feed this came from.</param>
/// <param name="AsOf">
/// When the row was written — the quote's own <c>QueryDate</c>, the same field
/// <see cref="Quote.AsOf"/> carries.
///
/// <para><b>A rate without its moment cannot be shown, only used.</b> The Kasa screen prints the has
/// rate a drawer's whole position is measured by, and a jeweler reading 7.000 ₺ needs to know whether
/// it was read a minute ago or during an outage forty minutes back. It rides with the price rather
/// than being fetched beside it, because a timestamp and a figure that travel apart eventually
/// describe two different readings.</para>
/// </param>
/// <remarks>
/// Unavailability is signalled by the outer nullable — when you hold a <see cref="MetalRate"/>, every
/// field is populated.
/// </remarks>
public sealed record MetalRate(decimal Price, Provider Source, DateTimeOffset AsOf);

/// <summary>
/// Metal gram rates returned by <see cref="IExchangeRateService.GetMetalRatesAsync"/>, denominated in
/// the <see cref="DisplayCurrency"/> the caller asked for (e.g. <c>HAS_USD</c> for
/// <see cref="DisplayCurrency.USD"/>).
/// </summary>
public sealed record MetalRatesResult(MetalRate? Gold, MetalRate? Silver);

/// <summary>A pair's newest reading, and the moment it was read.</summary>
public sealed record LastKnownMetalRate(decimal Price, DateTimeOffset AsOf);
