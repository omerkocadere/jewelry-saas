using System.Diagnostics;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// Resolves the live rate and the tenant's own buying/selling rates, then hands the arithmetic to
/// <see cref="ValuationMath"/>.
/// </summary>
/// <remarks>
/// <para>Deliberately does no arithmetic of its own — the maths is pinned by tests that need no database
/// and no rate feed, and keeping it that way is what makes them worth having.</para>
///
/// <para>Application, beside <see cref="Valuer"/>, because it does no I/O of its own either: the feed,
/// the coin catalog and the shop's rows all arrive through their own seams. The money price and the has
/// count of a valuable are the two halves of one question and live in one layer.</para>
/// </remarks>
internal sealed class ValuationService(
    TenantRateSheet rateSheet,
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

        // Unbarcoded jewellery is a valid valuable and not a counter one: there is no price to quote
        // for it. Answered as a refusal, so the switch below stays total over what the counter trades.
        if (!asset.Kind.IsOnTheCounter())
            return Result.Failure<ValuationResult>(ValuableErrors.NotOnTheCounter);

        return asset.Kind switch
        {
            ValuableKind.Cash => await ValueCashAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.GoldCoin => await ValueCoinAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.ScrapGold => await ValueScrapAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.GoldBar => await ValueBullionAsync(asset, quantity, side, currency, cancellationToken),
            ValuableKind.SilverBar => await ValueBullionAsync(asset, quantity, side, currency, cancellationToken),
            _ => throw new UnreachableException($"No valuation for {asset.Kind} — ValuableRef.IsValid should have rejected it"),
        };
    }

    /// <remarks>
    /// <para><b>One side of the has rate, as every metal line reads it.</b> The shop's spread is its two
    /// milyem; the market's bid and ask laid on top would charge the same spread twice —
    /// <see cref="ValueScrapAsync"/>'s rule, for its reason.</para>
    ///
    /// <para>Rounded the way a bar is (<see cref="ValuationMath.Bullion"/>): a gram of has is a gram of
    /// bullion at 1000‰, and the has line and the gram line are read side by side.</para>
    /// </remarks>
    public async Task<decimal?> QuotePureGoldAsync(
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        var rate = (await exchangeRates.GetMetalRatesAsync(currency, cancellationToken)).Gold?.Price;

        if (rate is not > 0m)
            return null;

        var fineness = ValuationRates.PureGoldPayableFineness(await rateSheet.PureGoldAsync(cancellationToken), side);

        return ValuationMath.Bullion(1m, fineness, rate.Value, pureGoldGrams: 1m).UnitPrice;
    }

    /// <summary>
    /// Cash is worth its face amount converted at the day's rate — against lira on the shop's side of
    /// the market with its own spread, otherwise at the ask — or, where no pair exists, whatever the
    /// operator types.
    /// </summary>
    private async Task<Result<ValuationResult>> ValueCashAsync(
        ValuableRef asset,
        decimal amount,
        ValuationSide side,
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

        // A note against lira is the shop's own trade: one side of the market, with the shop's spread
        // on top (ValuationRates.CashPayableRate). Every other cross is a conversion and stays at the ask.
        if (currency == ValuationRates.SpreadQuoteCurrency)
            return Result.Success(await NoteInLiraAsync(unit, source.Value, amount, side, cancellationToken));

        var rates = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return Result.Success(
            rates.GetValueOrDefault(source.Value) is decimal rate and > 0m
                ? ValuationMath.Cash(amount, rate)
                : ValuationResult.Unquoted()
        );
    }

    private async Task<ValuationResult> NoteInLiraAsync(
        SettlementUnit unit,
        DisplayCurrency source,
        decimal amount,
        ValuationSide side,
        CancellationToken cancellationToken
    )
    {
        if (await exchangeRates.GetNoteMarketAsync(source, cancellationToken) is not { } market)
            return ValuationResult.Unquoted();

        var spread = (await rateSheet.CurrenciesAsync(cancellationToken)).GetValueOrDefault(unit);

        return ValuationRates.CashPayableRate(market.BuyingPrice, market.SellingPrice, spread, side) is { } kur
            ? ValuationMath.Cash(amount, kur)
            : ValuationResult.Unquoted();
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
    /// Stamped bullion, gold or silver, priced per gram against the shop's own milyem and the live has
    /// rate of its metal.
    /// </summary>
    /// <remarks>
    /// <para><b>The shop's milyem × the live has kur, exactly as scrap is priced.</b> A bar used to be
    /// read off the market's own bar quote (<c>GRAM_ALTIN</c>/<c>AYAR_22</c>/<c>AYAR_14</c>, silver off
    /// <c>GUMUS_TL</c>'s two sides), which left the shop no say in its spread on a bar. The premium a
    /// certified bar carries over its metal is now the shop's satış milyemi, which may pass 1.</para>
    ///
    /// <para><b>The has rate's one side, not two.</b> The spread is the shop's two milyem; laying the
    /// market's bid/ask on top would charge the same spread twice — <see cref="ValueScrapAsync"/>'s
    /// rule, for its reason.</para>
    ///
    /// <para><b>A missing rate is unquoted, not an error</b> — the seller types a price and the fiş
    /// carries on.</para>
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
        var isGold = asset.Kind == ValuableKind.GoldBar;

        // Silver carries no gold, and the line's metal is booked in gold only.
        var pureGoldGrams = isGold ? PureMetal.GoldGrams(purity, grams) : 0m;

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var rate = (isGold ? metals.Gold : metals.Silver)?.Price;

        if (rate is not > 0m)
            return Result.Success(ValuationResult.Unquoted(pureGoldGrams));

        var fineness = ValuationRates.BarPayableFineness(purity, await BarRateAsync(purity, cancellationToken), side);

        return Result.Success(ValuationMath.Bullion(grams, fineness, rate.Value, pureGoldGrams));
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

    /// <summary>The tenant's own rate for this purity, or <c>null</c> to fall back to the hallmark.</summary>
    /// <remarks>
    /// <para><b>Through <see cref="TenantRateSheet"/> rather than off the context.</b> This read its
    /// own dictionary once and relied on the global tenant filter to scope it — which it does not: a
    /// SuperAdmin request has no tenant, the filter is a bypass, and every shop's 22K row came back to
    /// be keyed by hallmark. The sheet states the scoping once and answers "no tenant, no rows", which
    /// puts an unscoped request back on the hallmark instead of on a stranger's milyem.</para>
    ///
    /// <para>Read once per scope, not once per call: a fiş values every scrap line and every scrap
    /// tender through here, and this is also the POS quote endpoint, which the dialog refires on every
    /// selection change and every fifteen seconds while it is open. The table is a handful of rows.</para>
    /// </remarks>
    private async Task<TenantScrapRate?> ScrapRateAsync(Karat purity, CancellationToken cancellationToken) =>
        (await rateSheet.ScrapAsync(cancellationToken)).GetValueOrDefault(purity);

    /// <summary>The tenant's own figures for bars at this hallmark, or <c>null</c> to fall back to the hallmark.</summary>
    /// <remarks><inheritdoc cref="ScrapRateAsync" path="/remarks/para[1]" /></remarks>
    private async Task<TenantBarRate?> BarRateAsync(Karat purity, CancellationToken cancellationToken) =>
        (await rateSheet.BarsAsync(cancellationToken)).GetValueOrDefault(purity);

    /// <summary>The tenant's own has multipliers for this coin, or <c>null</c> to fall back to the catalog.</summary>
    /// <remarks><inheritdoc cref="ScrapRateAsync" path="/remarks/para[1]" /></remarks>
    private async Task<TenantCoinRate?> CoinRateAsync(int coinId, CancellationToken cancellationToken) =>
        (await rateSheet.CoinsAsync(cancellationToken)).GetValueOrDefault(coinId);
}
