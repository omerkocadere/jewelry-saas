using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Compliance;

public class LiraValuationTests
{
    private static LiraValuation Valuation(
        decimal? gramRate = null,
        IReadOnlyDictionary<CurrencyCode, (decimal Bid, decimal Ask)>? pairs = null
    ) => new(new StubExchangeRateService(gramRate, pairs: pairs));

    [Fact]
    public async Task ALiraFis_HasFactorOne() =>
        // The stub has no pairs and throws if the conversion is asked for: lira is never converted.
        Assert.Equal(1m, await Valuation().FactorAsync(DisplayCurrency.TRY, CancellationToken.None));

    [Fact]
    public async Task ADollarFis_UsesTheConversionFactor()
    {
        var valuation = Valuation(
            pairs: new Dictionary<CurrencyCode, (decimal, decimal)> { [CurrencyCode.USD_TRY] = (41.4m, 41.5m) }
        );

        Assert.Equal(41.5m, await valuation.FactorAsync(DisplayCurrency.USD, CancellationToken.None));
    }

    [Fact]
    public async Task ADollarFis_WithoutAConversionRate_IsNull() =>
        Assert.Null(
            await Valuation(pairs: new Dictionary<CurrencyCode, (decimal, decimal)>())
                .FactorAsync(DisplayCurrency.USD, CancellationToken.None)
        );

    [Fact]
    public void AFis_IsTheLargerSide_InLira()
    {
        // The tenant gave 300.000 and took 100.000 + 255.000 (the second charged more than its line): it took more.
        var (amount, side) = LiraValuation.OfFis(300_000m, [(100_000m, 100_000m), (250_000m, 255_000m)], 0m, 0m, 1m);

        Assert.Equal((355_000m, TransactionSide.Received), (amount, side));
    }

    [Fact]
    public void AScrapPurchaseSettledInCash_IsOnTheReceivedSide()
    {
        // The tenant paid 200.000 in cash (an item line) for 28 g of fine gold it took in (a tender): the goods came in, so
        // it bought — though what went out and what came in are worth the same.
        var (amount, side) = LiraValuation.OfFis(200_000m, [(200_000m, 200_000m)], 0m, 28m, 1m);

        Assert.Equal((200_000m, TransactionSide.Received), (amount, side));
    }

    [Fact]
    public void ASaleSettledInCash_IsOnTheGaveSide()
    {
        var (amount, side) = LiraValuation.OfFis(200_000m, [(200_000m, 200_000m)], 28m, 0m, 1m);

        Assert.Equal((200_000m, TransactionSide.Gave), (amount, side));
    }

    [Fact]
    public void ATradeIn_GoesTheWayMostGoldWent()
    {
        // A ring out (10 g), scrap in (4 g), and the money the other way round: more gold left, so it is a sale.
        var (amount, side) = LiraValuation.OfFis(300_000m, [(310_000m, 310_000m)], 10m, 4m, 1m);

        Assert.Equal((310_000m, TransactionSide.Gave), (amount, side));
    }

    [Fact]
    public void ADollarSale_IsConvertedAndRounded()
    {
        var (amount, side) = LiraValuation.OfFis(10_000m, [(10_000m, 10_000m)], 0m, 0m, 41.5m);

        Assert.Equal((415_000m, TransactionSide.Gave), (amount, side));
    }

    [Fact]
    public async Task AGoldCollection_IsValuedAtTheGramRate() =>
        Assert.Equal(
            1_400_000m,
            await Valuation(gramRate: 3_500m).OfEntryAsync(SettlementUnit.PureGoldGram, 400m, CancellationToken.None)
        );

    [Fact]
    public async Task AGoldCollection_WithoutAGramRate_IsNull() =>
        Assert.Null(
            await Valuation(gramRate: null).OfEntryAsync(SettlementUnit.PureGoldGram, 400m, CancellationToken.None)
        );

    [Fact]
    public async Task ACurrencyWithoutARate_IsNull() =>
        // Sterling has no DisplayCurrency: nothing can say what it is worth in lira, and it is not guessed.
        Assert.Null(await Valuation().OfEntryAsync(SettlementUnit.GBP, 100m, CancellationToken.None));
}
