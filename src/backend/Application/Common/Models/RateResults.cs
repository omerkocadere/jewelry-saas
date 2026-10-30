using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Common.Models;

/// <summary>A validated rate value with the feed that supplied it.</summary>
/// <param name="Price">Validated <c>BuyingPrice</c> in the currency determined by the query context.</param>
/// <param name="Source">The feed this came from.</param>
/// <param name="AsOf">
/// When the row was written — the quote's own <c>QueryDate</c>.
///
/// <para><b>A rate without its moment cannot be shown, only used.</b> The Kasa screen prints the has
/// rate a drawer's contents are valued at, and a jeweler reading 7.000 ₺ needs to know whether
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

/// <summary>A pair's newest reading, the moment it was read, and where it was read from.</summary>
/// <param name="Price">The reading's bid — the side every price in the application is read from.</param>
/// <param name="Provider">The feed that wrote the row, or <c>null</c> where the caller does not know.</param>
/// <param name="SourceSymbol">
/// The feed's own name for the instrument — <c>ALTIN</c>, <c>GUMTRY</c> — or the two a derived cross came
/// out of (<c>GUMUSD/EURUSD</c>). <c>null</c> on rows written before the column existed.
/// </param>
public sealed record LastKnownMetalRate(
    decimal Price,
    DateTimeOffset AsOf,
    Provider? Provider = null,
    string? SourceSymbol = null
);

/// <summary>One rate copy held for a basket: the id the counter carries, and when the copy stops answering.</summary>
/// <param name="Id">
/// Random, and the whole credential. The lock carries no tenant's data — the rates are the same for
/// everyone — so whoever holds the id may price from the copy it names, and nobody can do more with it.
/// </param>
/// <param name="ExpiresAt">The first moment the lock no longer answers, on the server's clock.</param>
public sealed record RateLock(Guid Id, DateTimeOffset ExpiresAt);
