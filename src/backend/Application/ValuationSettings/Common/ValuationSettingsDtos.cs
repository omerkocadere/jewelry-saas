using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.Common;

/// <summary>
/// The tenant's three milyem figures for one hallmark — a gold karat per gram, or the silver bar per gram.
/// </summary>
/// <param name="BuyFineness">
/// Alış milyemi — what the tenant pays on. A jeweler takes 22K gold in at around 890‰ rather than its
/// 916‰ hallmark, and that gap is the margin on metal. The buying price of a gram is this × the live has
/// rate.
/// </param>
/// <param name="SellFineness">
/// Satış milyemi, the same way round. What the tenant charges for a gram — at 24 ayar, gram altın, which is the one
/// karat the counter hands out; at any other karat the figure a board shows beside the alış.
/// </param>
/// <param name="PureFineness">
/// What the tenant <i>counts</i> a gram as — its hasa dönüşüm çarpanı. A fiş earns the has difference
/// between what crossed the counter each way, so this figure decides the profit and the drawer's has
/// total while the two above only decide the money.
/// </param>
/// <remarks>
/// <b>A gold figure's alış and çarpan stop at 1; a satış, and a silver bar's every figure, may exceed it.</b>
/// Gold taken in goes to a refinery that pays for the metal in it and not a milyem more, so it is never bought
/// or counted over its mark; a gram altın is sold above its metal content because the market pays for a
/// certified, resaleable piece — a tenant that sells one at its 995 hallmark gives that premium away.
/// </remarks>
public sealed record FinenessRateDto(Karat Purity, decimal BuyFineness, decimal SellFineness, decimal PureFineness);

/// <summary>
/// One minted coin's alış milyemi, satış milyemi and hasa dönüşüm çarpanı — the same three figures a
/// scrap karat has, counted in has grams per piece rather than per gram.
/// </summary>
/// <param name="Code">
/// The stable identifier the display name is looked up from, client-side, as <c>goldCoin.{Code}</c> —
/// the same convention <c>GoldCoinDto</c> follows, and for the same reason: these are proper nouns in
/// every language.
/// </param>
/// <param name="PureGoldGrams">
/// Hasa dönüşüm çarpanı — what the tenant counts one piece as. Decides a fiş's profit, and nothing else.
/// </param>
/// <param name="BuyPureGoldGrams">
/// Alış milyemi. The buying price of one piece is this many grams at the day's has altın rate.
/// </param>
/// <param name="SellPureGoldGrams">Satış milyemi, the same way round.</param>
/// <param name="CatalogPureGoldGrams">
/// What the market counts one piece as — 1,605 for a çeyrek — and so what all three figures read when the
/// tenant has set nothing. Sent so the screen's "back to the default" puts back the catalog's number rather
/// than one it remembered or worked out.
/// </param>
public sealed record CoinRateDto(
    int GoldCoinId,
    string Code,
    decimal PureGoldGrams,
    decimal BuyPureGoldGrams,
    decimal SellPureGoldGrams,
    decimal CatalogPureGoldGrams
);

/// <summary>One coin's three figures as the screen saves them.</summary>
/// <remarks>
/// Narrower than <see cref="CoinRateDto"/> on purpose, for <see cref="FineRateInput"/>'s reason: the code and
/// the catalog figure are the screen's context, not the tenant's to write.
/// </remarks>
public sealed record CoinRateInput(
    int GoldCoinId,
    decimal PureGoldGrams,
    decimal BuyPureGoldGrams,
    decimal SellPureGoldGrams
);

/// <summary>The tenant's alış and satış milyem on a gram of has altın — the has line of its price boards.</summary>
/// <param name="BuyFineness">× the live has rate is what the board says the tenant pays for a gram of has. At most 1.</param>
/// <param name="SellFineness">× the live has rate is what it says the tenant charges. At least 1.</param>
/// <remarks>1 and 1 is the has itself on both sides — what a tenant that has set nothing quotes.</remarks>
public sealed record PureGoldRateDto(decimal BuyFineness, decimal SellFineness);

/// <summary>
/// The tenant's own has fiyatı for one register and money, beside the feed's own figure for it.
/// </summary>
/// <param name="GramPrice">
/// What the tenant says a gram of fine metal is worth, or <c>null</c> when it has set nothing and the pair
/// follows the feed.
/// </param>
/// <param name="SetAt">When the tenant last set it, or <c>null</c> when it has not.</param>
/// <param name="FeedGramPrice">
/// The newest figure the feed has for this pair at any age, or <c>null</c> when it has never quoted one.
/// <b>Shown, never used.</b> It is what lets the screen say how far the tenant's own figure has drifted —
/// the answer to a tenant price going stale without a chore every morning — and what tells a jeweler
/// whether clearing the row would leave them with a price at all.
/// </param>
/// <param name="FeedAsOf">When that feed figure was read.</param>
/// <param name="FeedProvider">The feed that published it, or <c>null</c> alongside a null figure.</param>
/// <param name="FeedSymbol">
/// The feed's own name for the instrument the figure was read off — <c>ALTIN</c>, <c>USDPURE</c>,
/// <c>GUMTRY</c> — or the two a derived cross came out of (<c>GUMUSD/EURUSD</c>: the feed quotes no
/// silver in euro, so it is silver's dollar bid over the euro's dollar ask). What lets the screen say
/// where a figure like "€1,33" came from rather than asking the jeweler to take it on trust.
/// </param>
public sealed record TenantFineRateDto(
    FineMetal Metal,
    DisplayCurrency Currency,
    decimal? GramPrice,
    DateTimeOffset? SetAt,
    decimal? FeedGramPrice,
    DateTimeOffset? FeedAsOf,
    Provider? FeedProvider,
    string? FeedSymbol
);

/// <summary>One has fiyatı as the screen saves it.</summary>
/// <param name="GramPrice">
/// <c>null</c> clears the tenant's figure and returns the pair to the feed. That is the whole of "go back
/// to the market", and it is why this is a nullable field rather than a second command.
/// </param>
/// <remarks>
/// Narrower than <see cref="TenantFineRateDto"/> on purpose: the feed's figure is the screen's context, not
/// the tenant's to write, and a save shape that carried it could be made to look as though it had been.
/// </remarks>
public sealed record FineRateInput(FineMetal Metal, DisplayCurrency Currency, decimal? GramPrice);

/// <summary>
/// The tenant's whole board, as one editable sheet: what it buys, sells and counts each valuable at, and
/// what it says a gram of fine metal costs.
/// </summary>
/// <remarks>
/// <para>Complete, never sparse: every gold karat, every coin the tenant trades and the silver bar's hallmark
/// come back whether or not the tenant has saved a row — the hallmark standing in for a
/// karat, the catalog convention for a coin. A screen that had to distinguish "not configured" from
/// "configured at the default" would make the jeweler discover a missing row by finding a price they did
/// not expect.</para>
///
/// <para><b>Gold and sarrafiye are one sheet.</b> Both are an alış milyemi, a satış milyemi and a hasa
/// dönüşüm çarpanı — a gold karat per gram, a coin per piece — and a tenant sets them in the same sitting,
/// so they load and save together.</para>
/// </remarks>
/// <param name="PureGoldRate">The has line's two milyem — 1 and 1 when the tenant has set none.</param>
public sealed record ValuationSettingsDto(
    IReadOnlyList<FinenessRateDto> GoldRates,
    IReadOnlyList<CoinRateDto> CoinRates,
    IReadOnlyList<FinenessRateDto> SilverBarRates,
    IReadOnlyList<TenantFineRateDto> FineRates,
    IReadOnlyList<CurrencyRateDto> CurrencyRates,
    PureGoldRateDto PureGoldRate
);

/// <summary>The tenant's spread on a foreign note against lira: lira under the bid, lira over the ask.</summary>
/// <remarks>Both zero is "no spread of our own" — the market's bid and ask, which is what no row means.</remarks>
public sealed record CurrencyRateDto(SettlementUnit Currency, decimal BuyMargin, decimal SellMargin);
