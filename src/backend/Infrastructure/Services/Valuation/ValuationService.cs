using System.Diagnostics;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Infrastructure.Services.Valuation;

/// <summary>
/// Resolves the live rate and the tenant's own buying/selling rates, then hands the arithmetic to
/// <see cref="ValuationMath"/>.
/// </summary>
/// <remarks>
/// Deliberately does no arithmetic of its own — the maths is pinned by tests that need no database
/// and no rate feed, and keeping it that way is what makes them worth having.
/// </remarks>
internal sealed class ValuationService(
    IApplicationDbContext dbContext,
    IExchangeRateService exchangeRates,
    IGoldCoinCatalog coinCatalog
) : IValuationService
{
    public async Task<Result<ValuationResult>> ValueAsync(
        ValuableRef asset,
        decimal quantity,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        if (!asset.IsValid())
            return Result.Failure<ValuationResult>(ValuableErrors.InvalidReference(asset.AssetKey));

        if (quantity < 0)
            return Result.Failure<ValuationResult>(ValuableErrors.NegativeQuantity);

        return asset.Kind switch
        {
            ValuableKind.Cash => await ValueCashAsync(asset, quantity, currency, cancellationToken),
            ValuableKind.GoldCoin => await ValueCoinAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.ScrapGold => await ValueScrapAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.GoldBar => await ValueBullionAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.SilverBar => await ValueSilverBullionAsync(quantity, side, currency, cancellationToken),
            _ => throw new UnreachableException($"No valuation for {asset.Kind} — ValuableRef.IsValid should have rejected it"),
        };
    }

    /// <summary>
    /// Cash is worth its face amount converted at the day's rate — or, where no pair exists, whatever
    /// the operator types.
    /// </summary>
    private async Task<Result<ValuationResult>> ValueCashAsync(
        ValuableRef asset,
        decimal amount,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var unit = asset.Currency!.Value;
        var source = unit.ToDisplayCurrency();

        // Sterling and Canadian dollars are tenders the counter takes but the rate feed has no pair
        // for. Unquoted rather than rejected: refusing the tender would be wrong, and pricing it as
        // if it were lira would be worse.
        if (source is null)
            return Result.Success(ValuationResult.Unquoted());

        if (source.Value == currency)
            return Result.Success(ValuationMath.Cash(amount, rate: 1m));

        var rates = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return Result.Success(
            rates.GetValueOrDefault(source.Value) is decimal rate and > 0m
                ? ValuationMath.Cash(amount, rate)
                : ValuationResult.Unquoted()
        );
    }

    /// <summary>Scrap gold, priced per gram against the has rate and the shop's own milyem.</summary>
    /// <remarks>
    /// <para><b>Scrap reads one side of the market, not two.</b> The spread here is the shop's, not
    /// the market's: it buys 22-karat at 890 milyem and sells it at 916, and that gap is the margin.
    /// Laying the market's bid/ask on top would charge the same spread twice.</para>
    ///
    /// <para><b>A missing gram rate is unquoted, not an error.</b> It used to fail the request
    /// outright, which meant that whenever the provider dropped out — and it drops out often — the
    /// counter could not take scrap at all, with a customer standing there. The scale still read a
    /// weight and the jeweler still knew the price; only the software refused. Now it does what it
    /// already did for sterling: hands back no price and lets the seller type one.</para>
    ///
    /// <para><b>The fine gold is computed once, above the branch.</b> Both paths hand back the same
    /// figure, so a request cannot answer differently depending on whether the feed happened to be
    /// up.</para>
    /// </remarks>
    private async Task<Result<ValuationResult>> ValueScrapAsync(
        ValuableRef asset,
        decimal grams,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var purity = asset.Purity!.Value;

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var rate = metals.Gold?.Price;

        // Physics is known either way, and the drawer still has to book the metal it received.
        var pureGoldGrams = PureMetal.GoldGrams(purity, grams);

        if (rate is not > 0m)
            return Result.Success(ValuationResult.Unquoted(pureGoldGrams));

        var fineness = ValuationRates.PayableFinenessFor(asset, await ScrapRateAsync(purity, cancellationToken), side);

        return Result.Success(ValuationMath.Scrap(grams, fineness, rate.Value, pureGoldGrams));
    }

    /// <summary>
    /// Stamped bullion, priced off the market's own quote for that exact hallmark of bar.
    /// </summary>
    /// <remarks>
    /// <para><b>A gram bar is a product, not raw metal, and each hallmark is its own product.</b> It
    /// has its own market with its own two sides — the provider files it under <c>SARRAFIYE</c> beside
    /// the coins — and pricing it off has was wrong twice over: it used the metal's quote instead of
    /// the bar's, and it multiplied that by a fineness. Measured live: 24K bar 7090,00/7176,93 against
    /// has 7126,48/7163,45, so the shop was overpaying about 27 lira a gram buying and undercharging
    /// about the same selling.</para>
    ///
    /// <para><b>22K and 14K bar are not derived from the 24K quote either.</b> The provider quotes all
    /// three directly (<c>GRAM_ALTIN</c>/<c>AYAR_22</c>/<c>AYAR_14</c> — see
    /// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>), and no fineness ratio is ever applied to
    /// get from one to another. <see cref="ValuableRef.IsValid"/> keeps a bar to exactly these three
    /// hallmarks (<c>KaratFineness.GoldBarKarats</c>) for the same reason — the market prints no bar
    /// quote for 8K/10K/18K/21K, so there is nothing honest to price one at.</para>
    ///
    /// <para>The line arithmetic lives in <see cref="ValuationMath.Bullion"/>, where tests can pin it
    /// without a database or a rate feed.</para>
    ///
    /// <para>Always priced off the lira quote and cross-converted: <see cref="CurrencyCode.GRAM_USD"/>/
    /// <see cref="CurrencyCode.GRAM_EUR"/> exist as their own direct quotes, but this method doesn't
    /// read them — a document in another currency converts at the ordinary cross-rate, same as the
    /// coins.</para>
    /// </remarks>
    private async Task<Result<ValuationResult>> ValueBullionAsync(
        ValuableRef asset,
        decimal grams,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var purity = asset.Purity!.Value;
        var pureGrams = PureMetal.GoldGrams(purity, grams);

        var code = purity switch
        {
            Karat.Karat24 => CurrencyCode.GRAM_ALTIN,
            Karat.Karat22 => CurrencyCode.AYAR_22,
            Karat.Karat14 => CurrencyCode.AYAR_14,
            _ => throw new UnreachableException($"No bar quote for {purity} — ValuableRef.IsValid should have rejected it"),
        };

        return await QuotedPriceAsync(code, side, currency, cancellationToken) is { } barGram
            ? Result.Success(ValuationMath.Bullion(purity, grams, barGram))
            : Result.Success(ValuationResult.Unquoted(pureGrams));
    }

    /// <summary>
    /// Silver bullion, priced off the two sides of the silver quote.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this is not <see cref="ValueBullionAsync"/> with a different symbol.</b> Gold has a
    /// bar market of its own — <c>GRAM_ALTIN</c> is quoted apart from <c>HAS_ALTIN</c>, on a spread
    /// twice as wide, which is the whole reason a gold bar is not priced off the metal. Silver has no
    /// such instrument: the provider publishes exactly one, <c>GUMUS_TL</c>, a gram of fine silver
    /// (see <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>). So a 999 bar is priced at the metal
    /// quote itself, and the shop's spread is the market's own bid/ask rather than a milyem.</para>
    ///
    /// <para>If the feed ever gains a silver-ingot symbol, this is the one method that changes —
    /// swap the code below and the two sides keep their meaning.</para>
    /// </remarks>
    private async Task<Result<ValuationResult>> ValueSilverBullionAsync(
        decimal grams,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        // 999 is the quote's own basis, so the bar lands on exactly the quoted price — the fineness
        // ratio that a gold bar needs would be 1 here, and writing it would only invite someone to
        // generalise it to a hallmark this kind does not have.
        return await QuotedPriceAsync(CurrencyCode.GUMUS_TL, side, currency, cancellationToken) is { } gramRate
            ? Result.Success(ValuationMath.SilverBullion(grams, gramRate))
            : Result.Success(ValuationResult.Unquoted());
    }

    /// <summary>
    /// Minted coins, priced off the shop's own has multiplier for the piece and the day's has rate.
    /// </summary>
    /// <remarks>
    /// <para><b>A sarraf prices coins in has.</b> A çeyrek is "1,605 has", bought at 1,585 and sold at
    /// 1,625, and the lira price is whatever that many grams cost today. Reading a provider's lira
    /// quote for the piece instead — plus a percentage the shop set — meant a coin nobody quotes could
    /// not be priced at all, and no coin could be priced during an outage. Now one gram rate prices
    /// every piece in the catalog, and the shop's own figures decide the spread.</para>
    ///
    /// <para><b>The drawer books the catalog's figure, not the tenant's.</b> What a piece is worth to
    /// this shop is policy; what a çeyrek counts for is the same on every board in the country, and a
    /// drawer whose has total moved when the owner edited a sheet would restate metal it never
    /// received. The tenant's has çarpanı is what a fiş measures its profit against — a document
    /// figure, not a stock one.</para>
    ///
    /// <para><b>A missing gram rate is unquoted, not an error</b> — the same rule as scrap: the seller
    /// types a price and the fiş carries on.</para>
    /// </remarks>
    private async Task<Result<ValuationResult>> ValueCoinAsync(
        ValuableRef asset,
        decimal count,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var coinId = asset.GoldCoinId!.Value;

        // The catalog rather than a query per call: this is also the POS quote endpoint, which the
        // dialog refires on every selection change and every fifteen seconds while it is open.
        var catalog = await coinCatalog.AllAsync(cancellationToken);

        if (!catalog.TryGetValue(coinId, out var coin))
            return Result.Failure<ValuationResult>(ValuableErrors.CoinNotFound(coinId));

        var pureGrams = coin.PureGoldGrams * count;

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var gramRate = metals.Gold?.Price;

        if (gramRate is not > 0m)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var rate = await CoinRateAsync(coinId, cancellationToken);

        return Result.Success(
            ValuationMath.Coin(
                coin.PureGoldGrams,
                ValuationRates.CoinPayablePureGoldGrams(coin, rate, side),
                count,
                gramRate.Value
            )
        );
    }

    /// <summary>
    /// The price of one unit of <paramref name="code"/> on this side of the trade, in the document's
    /// currency — or <c>null</c> when the provider has no quote or no cross-rate.
    /// </summary>
    /// <remarks>
    /// <para>Both quoted kinds — gold bar and silver bar — read a quote, pick a side and cross into the
    /// document's currency, and each treats a gap at either step the same way: <b>unquoted is not an
    /// error</b>. The seller types a price and the fiş carries on. Written out per kind, that rule was
    /// a chance per kind to turn an outage into a failed sale.</para>
    ///
    /// <para>Coins no longer come through here: they price off the has gram rate and the shop's own
    /// multipliers, so a bar quote is the only market figure a whole piece is still read from.</para>
    /// </remarks>
    private async Task<decimal?> QuotedPriceAsync(
        CurrencyCode code,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var quote = await exchangeRates.GetQuoteAsync(code, cancellationToken);

        return quote is null ? null : await InDisplayCurrencyAsync(quote.For(side), currency, cancellationToken);
    }

    /// <summary>
    /// A lira figure in the document's currency, or <c>null</c> when the cross-rate is unavailable.
    /// </summary>
    private async Task<decimal?> InDisplayCurrencyAsync(
        decimal lira,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        if (currency == DisplayCurrency.TRY)
            return lira;

        var rates = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return rates.GetValueOrDefault(DisplayCurrency.TRY) is decimal factor and > 0m ? lira * factor : null;
    }

    /// <summary>The tenant's own rate for this purity, or <c>null</c> to fall back to the hallmark.</summary>
    /// <remarks>
    /// <para>The global tenant filter scopes this — no explicit TenantId predicate belongs here.</para>
    /// <para>Read once per scope, not once per call: a fiş values every scrap line and every scrap
    /// tender through here, and this is also the POS quote endpoint, which the dialog refires on every
    /// selection change and every fifteen seconds while it is open. The table is a handful of rows.</para>
    /// </remarks>
    private async Task<TenantScrapRate?> ScrapRateAsync(Karat purity, CancellationToken cancellationToken)
    {
        _scrapRates ??= await dbContext.TenantScrapRates.AsNoTracking().ToDictionaryAsync(r => r.Purity, cancellationToken);

        return _scrapRates.GetValueOrDefault(purity);
    }

    /// <summary>The tenant's own has multipliers for this coin, or <c>null</c> to fall back to the catalog.</summary>
    /// <remarks><inheritdoc cref="ScrapRateAsync" path="/remarks/para[2]" /></remarks>
    private async Task<TenantCoinRate?> CoinRateAsync(int coinId, CancellationToken cancellationToken)
    {
        _coinRates ??= await dbContext.TenantCoinRates.AsNoTracking().ToDictionaryAsync(r => r.GoldCoinId, cancellationToken);

        return _coinRates.GetValueOrDefault(coinId);
    }

    /// <summary>
    /// Scope-lifetime memos. The service is scoped, so these live for one request and no longer —
    /// a tenant's rates changing mid-request is not a thing that happens.
    /// </summary>
    private Dictionary<Karat, TenantScrapRate>? _scrapRates;
    private Dictionary<int, TenantCoinRate>? _coinRates;
}
