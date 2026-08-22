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
            return Result.Success(Unquoted);

        if (source.Value == currency)
            return Result.Success(ValuationMath.Cash(amount, rate: 1m));

        var rates = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return Result.Success(
            rates.GetValueOrDefault(source.Value) is decimal rate and > 0m
                ? ValuationMath.Cash(amount, rate)
                : Unquoted
        );
    }

    /// <summary>Scrap and bullion, priced per gram of fine metal.</summary>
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

        if (rate is not > 0m)
        {
            return Result.Failure<ValuationResult>(
                isSilver ? ExchangeRateErrors.SilverRateUnavailable : ExchangeRateErrors.GoldRateUnavailable
            );
        }

        // The bullion-vs-scrap rule lives in ValuationRates, where it is pinned by tests that need
        // neither a database nor a rate feed.
        var fineness = ValuationRates.PayableFinenessFor(asset, await ScrapRateAsync(purity, cancellationToken), side);

        return Result.Success(ValuationMath.Metal(purity, grams, fineness, rate.Value));
    }

    /// <summary>Minted coins, priced off their fine gold plus the shop's premium over melt.</summary>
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

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);

        if (metals.Gold?.Price is not > 0m)
            return Result.Failure<ValuationResult>(ExchangeRateErrors.GoldRateUnavailable);

        var premium = await dbContext
            .TenantCoinPremiums.FirstOrDefaultAsync(p => p.GoldCoinId == coinId, cancellationToken);

        return Result.Success(
            ValuationMath.Coin(
                coin.PureGoldGrams,
                count,
                ValuationRates.PremiumPercent(premium, side),
                metals.Gold.Price
            )
        );
    }

    /// <summary>The tenant's own rate for this purity, or <c>null</c> to fall back to the hallmark.</summary>
    /// <remarks>The global tenant filter scopes this — no explicit TenantId predicate belongs here.</remarks>
    private Task<TenantScrapRate?> ScrapRateAsync(Karat purity, CancellationToken cancellationToken) =>
        dbContext.TenantScrapRates.FirstOrDefaultAsync(r => r.Purity == purity, cancellationToken);

    /// <summary>No quote available — the operator supplies the price.</summary>
    private static ValuationResult Unquoted => new(UnitPrice: 0m, Amount: 0m, PureGoldGrams: 0m, RateUsed: null);
}
