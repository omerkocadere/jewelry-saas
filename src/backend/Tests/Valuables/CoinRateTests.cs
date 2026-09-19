using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Common;
using KuyumSmart.Application.Valuables.SaveCoinRates;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins the sarrafiye sheet: the three has multipliers a shop trades coins on, what a shop that has set
/// none trades at, and the prices the multipliers produce.
/// </summary>
/// <remarks>
/// <para><b>A sarraf prices coins in has.</b> A çeyrek is "1,605 has", bought at 1,585 and sold at
/// 1,625; the lira price is whatever that many grams cost today. The old model read a provider's lira
/// quote for the piece and widened it by a percentage — which could price no coin during an outage and
/// no unquoted coin ever.</para>
///
/// <para><b>The gap between the has çarpanı and the two prices is the profit</b>, and it is earned when
/// the piece moves, not when it is revalued. Buying a çeyrek at 1,585 and counting it at 1,605 books
/// 0,020 has the moment it crosses the counter.</para>
/// </remarks>
public class CoinRateTests
{
    /// <summary>A round has rate, so every price below stays checkable by eye.</summary>
    private const decimal HasGramRate = 7000m;

    /// <summary>The çeyrek from spec §1.3: counted at 1,605, bought at 1,585, sold at 1,625.</summary>
    private static readonly GoldCoin Ceyrek = new()
    {
        Id = 3,
        Code = GoldCoinCatalog.CeyrekYeni,
        GramWeight = 1.7540m,
        Fineness = 0.916m,
        PureGoldGrams = 1.605m,
    };

    private static TenantCoinRate ShopRate =>
        new()
        {
            GoldCoinId = Ceyrek.Id,
            PureGoldGrams = 1.605m,
            BuyPureGoldGrams = 1.585m,
            SellPureGoldGrams = 1.625m,
        };

    // ── What a shop that has configured nothing trades at ─────────────────────

    [Fact]
    public void WithNoRow_AllThreeFigures_AreTheCatalogHas()
    {
        // Nothing configured means the shop trades at exactly the market convention: it earns no margin
        // on a coin and can never accidentally trade at a loss. Inventing a spread would have the shop
        // charging something it never agreed to.
        Assert.Equal(1.605m, ValuationRates.CoinPureGoldGrams(Ceyrek, rate: null));
        Assert.Equal(1.605m, ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate: null, ValuationSide.Buy));
        Assert.Equal(1.605m, ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate: null, ValuationSide.Sell));
    }

    [Fact]
    public void WithNoRow_APurchaseEarnsNothing()
    {
        // Why the fallback is the catalog figure and not something invented: paid and counted coincide,
        // so the has difference a fiş reports on the piece is exactly zero.
        var counted = ValuationRates.CoinPureGoldGrams(Ceyrek, rate: null);
        var paid = ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate: null, ValuationSide.Buy);

        Assert.Equal(0m, counted - paid);
    }

    [Fact]
    public void WithARow_EachSide_ReadsItsOwnFigure()
    {
        var rate = ShopRate;

        Assert.Equal(1.605m, ValuationRates.CoinPureGoldGrams(Ceyrek, rate));
        Assert.Equal(1.585m, ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate, ValuationSide.Buy));
        Assert.Equal(1.625m, ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate, ValuationSide.Sell));
    }

    // ── The price the multipliers produce ─────────────────────────────────────

    /// <summary>A coin line, composed exactly the way <c>ValuationService.ValueCoinAsync</c> composes it.</summary>
    private static ValuationResult Price(TenantCoinRate? rate, ValuationSide side, decimal count = 1m) =>
        ValuationMath.Coin(
            ValuationRates.CoinPureGoldGrams(Ceyrek, rate),
            ValuationRates.CoinPayablePureGoldGrams(Ceyrek, rate, side),
            count,
            HasGramRate
        );

    [Fact]
    public void Selling_IsTheSatisCarpani_TimesTheHasRate()
    {
        // 1,625 × 7.000 = 11.375,00 — spec §1.1 example 3.
        Assert.Equal(11_375.00m, Price(ShopRate, ValuationSide.Sell).UnitPrice);
    }

    [Fact]
    public void Buying_IsTheAlisCarpani_TimesTheHasRate()
    {
        // 1,585 × 7.000 = 11.095,00 — spec §1.1 example 4.
        Assert.Equal(11_095.00m, Price(ShopRate, ValuationSide.Buy).UnitPrice);
    }

    [Fact]
    public void WithNoRow_BothSides_PriceAtTheCatalogHas()
    {
        // 1,605 × 7.000 = 11.235,00 either way: an unconfigured shop quotes one price and makes nothing.
        Assert.Equal(11_235.00m, Price(rate: null, ValuationSide.Buy).UnitPrice);
        Assert.Equal(11_235.00m, Price(rate: null, ValuationSide.Sell).UnitPrice);
    }

    [Fact]
    public void TheDrawer_BooksTheHasCarpani_WhicheverSideTheTradeWas()
    {
        // Price and metal move independently: the spread is money and never becomes gold in a drawer.
        Assert.Equal(1.605m, Price(ShopRate, ValuationSide.Buy).PureGoldGrams);
        Assert.Equal(1.605m, Price(ShopRate, ValuationSide.Sell).PureGoldGrams);
    }

    [Fact]
    public void TheLine_MultipliesByTheCount()
    {
        var two = Price(ShopRate, ValuationSide.Sell, count: 2m);

        Assert.Equal(11_375.00m, two.UnitPrice);
        Assert.Equal(22_750.00m, two.Amount);
        Assert.Equal(3.210m, two.PureGoldGrams);
    }

    [Fact]
    public void TheRateRecorded_IsTheHasGramRate()
    {
        // The only market figure that took part in this price. A coin quote would name arithmetic that
        // never happened — the point of the rewrite is that no provider quote is read at all.
        Assert.Equal(HasGramRate, Price(ShopRate, ValuationSide.Sell).RateUsed);
    }

    [Fact]
    public void SellingAtTheSatisCarpani_EarnsTheGapAgainstTheHasCarpani()
    {
        // Spec §1.1 example 3 end to end: 11.375 ₺ in is 1,625 has, the çeyrek out is 1,605 — the fiş
        // earns 0,020. The same gap example 4 earns buying, which is why both sides are stored.
        var sold = Price(ShopRate, ValuationSide.Sell);
        var hasIn = ValuationMath.FineGramsOf(sold.Amount!.Value, HasGramRate);

        Assert.Equal(1.625m, hasIn);
        Assert.Equal(0.020m, hasIn - sold.PureGoldGrams);
    }

    // ── The catalog defaults ──────────────────────────────────────────────────

    [Theory]
    [InlineData(GoldCoinCatalog.CeyrekEski, 1.605)]
    [InlineData(GoldCoinCatalog.CeyrekYeni, 1.605)]
    [InlineData(GoldCoinCatalog.YarimEski, 3.210)]
    [InlineData(GoldCoinCatalog.TamEski, 6.420)]
    [InlineData(GoldCoinCatalog.AtaEski, 6.610)]
    [InlineData(GoldCoinCatalog.AtaYeni, 6.610)]
    [InlineData(GoldCoinCatalog.Resat, 6.610)]
    [InlineData(GoldCoinCatalog.Hamit, 6.610)]
    [InlineData(GoldCoinCatalog.GremseEski, 16.525)]
    [InlineData(GoldCoinCatalog.BesibirlikEski, 33.049)]
    public void TheCatalogHas_IsWhatTheBoardQuotes(string code, decimal expected)
    {
        // spec §1.3. The market's figure, not the assay's: a çeyrek's metal is 1.606664 g and the board
        // says 1,605, a beşibirlik is 33,049 rather than the 33,050 five ata would give. Every shop
        // counts, quotes and settles on the board.
        Assert.Equal(expected, GoldCoinCatalog.All.Single(c => c.Code == code).PureGoldGrams);
    }

    // ── The validator ────────────────────────────────────────────────────────

    private static readonly SaveCoinRatesCommandValidator Validator = new(
        new FakeGoldCoinCatalog(Ceyrek),
        new FakeLocalizer()
    );

    private static SaveCoinRatesCommand Sheet(decimal pure, decimal buy, decimal sell) =>
        new([new CoinRateDto(Ceyrek.Id, Ceyrek.Code, pure, buy, sell)]);

    [Fact]
    public async Task TheSheetAShopStartsWith_Saves()
    {
        var result = await Validator.TestValidateAsync(Sheet(1.605m, 1.585m, 1.625m));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task BuyingAboveSelling_IsRefused()
    {
        // A coin bought for more has than it is sold for loses metal on every round trip of the same
        // piece, and nothing on screen would explain why the drawer keeps shrinking.
        var result = await Validator.TestValidateAsync(Sheet(1.605m, 1.700m, 1.625m));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.CoinBuyOverSell");
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.605)]
    public async Task AMultiplierOfNothingOrLess_IsRefused(decimal pure)
    {
        // A çeyrek counted as zero has prices at nothing and books a whole coin's worth of profit on the
        // way out.
        var result = await Validator.TestValidateAsync(Sheet(pure, 1.585m, 1.625m));

        result.ShouldHaveValidationErrorFor("Rates[0].PureGoldGrams");
    }

    [Fact]
    public async Task AFourthDecimal_IsRefused()
    {
        // The column holds three, which is the module's has precision and finer than any board quotes.
        // A fourth would be rounded away on the way in, so the shop would save one multiplier and price
        // against another.
        var result = await Validator.TestValidateAsync(Sheet(1.6055m, 1.585m, 1.625m));

        result.ShouldHaveValidationErrorFor("Rates[0].PureGoldGrams");
    }

    [Fact]
    public async Task ThreeDecimalsWithTrailingZeros_AreAccepted()
    {
        // 1,600 is three decimals however a client serialized it. Counting trailing zeros would refuse a
        // figure the screen itself renders.
        var result = await Validator.TestValidateAsync(Sheet(1.6000m, 1.5000m, 1.7000m));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task AThousandHasAPiece_IsRefused()
    {
        // The largest piece the market mints is a beşibirlik at 33 has. Past three figures the number is
        // a slipped decimal point, and it lands in the column every coin price multiplies out of.
        var result = await Validator.TestValidateAsync(Sheet(1000m, 1.585m, 1.625m));

        result.ShouldHaveValidationErrorFor("Rates[0].PureGoldGrams");
    }

    [Fact]
    public async Task ACoinTheCatalogDoesNotHave_IsRefused()
    {
        var command = new SaveCoinRatesCommand([new CoinRateDto(999, "NOPE", 1.605m, 1.585m, 1.625m)]);

        var result = await Validator.TestValidateAsync(command);

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.CoinRateUnknownCoin");
    }

    [Fact]
    public async Task ARetiredCoin_IsRefused()
    {
        // A retired mintage still has movements pointing at it, but nobody is setting a multiplier for a
        // coin the shop no longer trades — it would be a figure no screen lists and no price reads.
        var retired = new GoldCoin
        {
            Id = 7,
            Code = GoldCoinCatalog.Resat,
            PureGoldGrams = 6.610m,
            IsActive = false,
        };
        var validator = new SaveCoinRatesCommandValidator(new FakeGoldCoinCatalog(retired), new FakeLocalizer());

        var result = await validator.TestValidateAsync(
            new SaveCoinRatesCommand([new CoinRateDto(retired.Id, retired.Code, 6.610m, 6.500m, 6.700m)])
        );

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.CoinRateUnknownCoin");
    }

    [Fact]
    public async Task TwoRowsForOneCoin_AreRefused()
    {
        var command = new SaveCoinRatesCommand(
            [
                new CoinRateDto(Ceyrek.Id, Ceyrek.Code, 1.605m, 1.585m, 1.625m),
                new CoinRateDto(Ceyrek.Id, Ceyrek.Code, 1.600m, 1.580m, 1.620m),
            ]
        );

        var result = await Validator.TestValidateAsync(command);

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.DuplicateCoinRate");
    }

    /// <summary>The coin catalog, in memory.</summary>
    private sealed class FakeGoldCoinCatalog(params GoldCoin[] coins) : IGoldCoinCatalog
    {
        private readonly Dictionary<int, GoldCoin> _coins = coins.ToDictionary(c => c.Id);

        public Task<IReadOnlyDictionary<int, GoldCoin>> AllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<int, GoldCoin>>(_coins);

        public Task<Result> EnsureKnownAsync(IEnumerable<int> coinIds, CancellationToken cancellationToken) =>
            Task.FromResult(
                coinIds.FirstOrDefault(id => !_coins.ContainsKey(id)) is { } unknown and not 0
                    ? Result.Failure(ValuableErrors.CoinNotFound(unknown))
                    : Result.Success()
            );
    }
}
