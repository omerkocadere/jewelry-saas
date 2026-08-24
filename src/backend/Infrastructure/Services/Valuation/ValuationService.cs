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
internal sealed class ValuationService(IApplicationDbContext dbContext, IExchangeRateService exchangeRates)
    : IValuationService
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
            ValuableKind.GoldBar => await ValueBullionAsync(asset, quantity, side, currency, cancellationToken),
            _ => await ValueScrapAsync(asset, quantity, side, currency, cancellationToken),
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

    /// <summary>Scrap, priced per gram against the has rate and the shop's own milyem.</summary>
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
        var isSilver = asset.Kind == ValuableKind.ScrapSilver;

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var rate = (isSilver ? metals.Silver : metals.Gold)?.Price;

        // Physics is known either way, and the drawer still has to book the metal it received.
        var pureGrams = isSilver ? 0m : PureMetal.Grams(purity, grams);

        if (rate is not > 0m)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var fineness = ValuationRates.PayableFinenessFor(asset, await ScrapRateAsync(purity, cancellationToken), side);

        return Result.Success(ValuationMath.Metal(purity, grams, fineness, rate.Value));
    }

    /// <summary>
    /// Stamped bullion, priced off the market's own quote for a bar.
    /// </summary>
    /// <remarks>
    /// <para><b>A gram bar is a product, not raw metal.</b> It has its own market with its own two
    /// sides — the provider files it under <c>SARRAFIYE</c> beside the coins — and pricing it off has
    /// was wrong twice over: it used the metal's quote instead of the bar's, and it multiplied that by
    /// a fineness, when <see cref="CurrencyCode.GRAM_ALTIN"/> already <i>is</i> the price of one gram of
    /// 24-karat bar. Measured live: bar 7090,00/7176,93 against has 7126,48/7163,45, so the shop was
    /// overpaying about 27 lira a gram buying and undercharging about the same selling.</para>
    ///
    /// <para>The hallmark arithmetic — a 24-karat bar landing on exactly the quote, a lower one on its
    /// share of it — lives in <see cref="ValuationMath.Bullion"/>, where tests can pin it without a
    /// database or a rate feed.</para>
    ///
    /// <para>Always priced off the lira quote and cross-converted: <see cref="CurrencyCode.GRAM_USD"/>/
    /// <see cref="CurrencyCode.GRAM_EUR"/> exist as their own direct quotes (see
    /// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>), but this method doesn't read them — a
    /// document in another currency converts at the ordinary cross-rate, same as the coins.</para>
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
        var pureGrams = PureMetal.Grams(purity, grams);

        var quote = await exchangeRates.GetQuoteAsync(CurrencyCode.GRAM_ALTIN, cancellationToken);

        if (quote is null)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var barGramInLira = side == ValuationSide.Buy ? quote.Buy : quote.Sell;

        return await InDisplayCurrencyAsync(barGramInLira, currency, cancellationToken) is { } barGram
            ? Result.Success(ValuationMath.Bullion(purity, grams, barGram))
            : Result.Success(ValuationResult.Unquoted(pureGrams));
    }

    /// <summary>
    /// Minted coins, priced off the market's own quote for them plus the shop's margin.
    /// </summary>
    /// <remarks>
    /// <para><b>Quoted, never computed.</b> A çeyrek does not cost what the gold in it costs. The
    /// arithmetic that used to derive one from the catalog weight disagreed with the market by 3% on
    /// the gremse, and there was nothing on screen to say so.</para>
    ///
    /// <para>Providers quote coins in lira. A document in another currency converts at the ordinary
    /// cross-rate — coins have a Turkish market and no direct pair.</para>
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

        var coin = await dbContext.GoldCoins.FirstOrDefaultAsync(c => c.Id == coinId, cancellationToken);

        if (coin is null)
            return Result.Failure<ValuationResult>(ValuableErrors.CoinNotFound(coinId));

        var pureGrams = coin.PureGoldGrams * count;

        // No symbol means no provider carries this coin — reşat, hamit, or one the shop added. That
        // is a permanent state, not an outage, and it ends the same way: the seller types a price.
        if (coin.RateSymbol is not { } symbol)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var quote = await exchangeRates.GetQuoteAsync(symbol, cancellationToken);

        if (quote is null)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var priceInLira = side == ValuationSide.Buy ? quote.Buy : quote.Sell;
        var priceResult = await InDisplayCurrencyAsync(priceInLira, currency, cancellationToken);

        if (priceResult is not { } price)
            return Result.Success(ValuationResult.Unquoted(pureGrams));

        var margin = await dbContext.TenantCoinMargins.FirstOrDefaultAsync(m => m.GoldCoinId == coinId, cancellationToken);

        return Result.Success(
            ValuationMath.Coin(coin.PureGoldGrams, count, price, ValuationRates.MarginPercent(margin, side), side)
        );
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
    /// <remarks>The global tenant filter scopes this — no explicit TenantId predicate belongs here.</remarks>
    private Task<TenantScrapRate?> ScrapRateAsync(Karat purity, CancellationToken cancellationToken) =>
        dbContext.TenantScrapRates.FirstOrDefaultAsync(r => r.Purity == purity, cancellationToken);

}
