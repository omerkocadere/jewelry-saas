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
            _ => await ValueMetalAsync(asset, quantity, side, currency, cancellationToken),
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

    /// <summary>Scrap and bullion, priced per gram of fine metal.</summary>
    /// <remarks>
    /// <b>A missing gram rate is unquoted, not an error.</b> It used to fail the request outright,
    /// which meant that whenever the provider dropped out — and it drops out often — the counter could
    /// not take scrap at all, with a customer standing there. The scale still read a weight and the
    /// jeweler still knew the price; only the software refused. Now it does what it already did for
    /// sterling: hands back no price and lets the seller type one.
    /// </remarks>
    private async Task<Result<ValuationResult>> ValueMetalAsync(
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

        // The bullion-vs-scrap rule lives in ValuationRates, where it is pinned by tests that need
        // neither a database nor a rate feed.
        var fineness = ValuationRates.PayableFinenessFor(asset, await ScrapRateAsync(purity, cancellationToken), side);

        return Result.Success(ValuationMath.Metal(purity, grams, fineness, rate.Value));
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
