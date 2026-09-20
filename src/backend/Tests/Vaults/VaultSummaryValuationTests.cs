using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The Kasa card: every holding in has, and one total a jeweler can trust.
/// </summary>
/// <remarks>
/// <para>The figures are the owner's own — has altın 7.000 ₺, 14K counted at 570 milyem, a çeyrek at
/// 1,605 has. Five çeyrek, 2,60 g of 14K hurda and 2.000 ₺ come to 8,025 + 1,482 + 0,286 = 9,793 has
/// altın, and that is the number the card has to print.</para>
///
/// <para>No database and no feed: the board is built by hand, exactly as the <c>Valuer</c> would hand
/// it over.</para>
/// </remarks>
public class VaultSummaryValuationTests
{
    private const decimal HasAltinTry = 7_000m;
    private const decimal HasAltinUsd = 200m;
    private const int CeyrekId = 7;

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 17, 11, 32, 0, TimeSpan.Zero);

    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(HasAltinTry, PureGoldRateSource.Feed, ReadAt),
            [DisplayCurrency.USD] = new(HasAltinUsd, PureGoldRateSource.Feed, ReadAt),
        },
        SilverRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, ReadAt),
        },
        FineConversions = Boards.Conversions(
            scrap: new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m },
            coins: new Dictionary<int, decimal> { [CeyrekId] = 1.605m }
        ),
    };

    private static readonly ValuableRef Ceyrek = ValuableRef.Coin(CeyrekId);
    private static readonly ValuableRef Hurda14 = ValuableRef.ScrapGold(Karat.Karat14);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);
    private static readonly ValuableRef Sterling = ValuableRef.Cash(SettlementUnit.GBP);
    private static readonly ValuableRef SilverBar = ValuableRef.SilverBar(Karat.Silver999);

    private static VaultSummaryDto Summary(params (ValuableRef Asset, decimal Quantity)[] held) =>
        VaultSummaryMapper.Map(Vault.OpenDrawer("Çekmece 1", storeId: 1), held, Board, lastMovementAt: null);

    private static VaultHoldingDto Row(VaultSummaryDto summary, ValuableRef asset) =>
        Assert.Single(summary.Holdings, h => h.Asset.AssetKey == asset.AssetKey);

    [Fact]
    public void EveryGoldHolding_AndTheCash_AddUpToOneHasAltinTotal()
    {
        var summary = Summary((Ceyrek, 5m), (Hurda14, 2.60m), (Lira, 2_000m));

        Assert.Equal(8.025m, Row(summary, Ceyrek).FineValue);
        Assert.Equal(1.482m, Row(summary, Hurda14).FineValue);
        Assert.Equal(0.286m, Row(summary, Lira).FineValue);

        Assert.Equal(9.793m, summary.TotalPureGold);
        Assert.Equal(0m, summary.TotalPureSilver);
        Assert.True(summary.IsTotalPureGoldComplete);
        Assert.All(summary.Holdings, h => Assert.Equal(FineMetal.Gold, h.FineMetal));
    }

    [Fact]
    public void SilverIsTotalledApart_AndNeverConvertedIntoGold()
    {
        var summary = Summary((Ceyrek, 5m), (SilverBar, 100m));

        var bar = Row(summary, SilverBar);
        Assert.Equal(FineMetal.Silver, bar.FineMetal);
        Assert.Equal(99.900m, bar.FineValue);

        Assert.Equal(99.900m, summary.TotalPureSilver);
        Assert.Equal(8.025m, summary.TotalPureGold);
        Assert.True(summary.IsTotalPureGoldComplete);
        Assert.True(summary.IsTotalPureSilverComplete);
    }

    /// <summary>
    /// Sterling has no has pair, so its row says so and the total admits it is short — never a
    /// partial figure presented as the whole drawer.
    /// </summary>
    [Fact]
    public void ARowNothingCanValue_HasNoFigure_AndMarksTheTotalIncomplete()
    {
        var summary = Summary((Ceyrek, 5m), (Sterling, 200m));

        var gbp = Row(summary, Sterling);
        Assert.Null(gbp.FineValue);
        Assert.Equal(200m, gbp.Quantity);

        Assert.False(summary.IsTotalPureGoldComplete);
        Assert.Equal(8.025m, summary.TotalPureGold);
    }

    /// <summary>
    /// A short total says so about its own register and nothing about the other one.
    /// </summary>
    /// <remarks>
    /// <para>The sterling note is money, so it shortens the drawer's has altın; the 999 bar beside it
    /// is measured off its hallmark, so the has gümüş total is exactly the drawer's silver. One flag
    /// for both registers marked the silver short as well — a warning over a figure that is whole,
    /// which is how a jeweler learns to ignore warnings.</para>
    ///
    /// <para><b>The mirror case has no route today</b>, and that is why the flag is per register rather
    /// than derived: a silver row can only be a bar, and a bar counts at its hallmark with no rate in
    /// the arithmetic, so nothing can leave it unvalued. The day a silver valuable needs a rate the
    /// card is already right. The client pins both directions — <c>vault-contents-view.spec.ts</c>.</para>
    /// </remarks>
    [Fact]
    public void AnUnvaluedGoldRow_LeavesTheSilverTotalWhole()
    {
        var summary = Summary((Ceyrek, 5m), (Sterling, 200m), (SilverBar, 100m));

        Assert.False(summary.IsTotalPureGoldComplete);
        Assert.Equal(8.025m, summary.TotalPureGold);

        Assert.True(summary.IsTotalPureSilverComplete);
        Assert.Equal(99.900m, summary.TotalPureSilver);
    }

    [Fact]
    public void CashWithNoRateToday_IsUnvaluedToo()
    {
        var summary = Summary((ValuableRef.Cash(SettlementUnit.EUR), 100m));

        Assert.Null(Assert.Single(summary.Holdings).FineValue);
        Assert.False(summary.IsTotalPureGoldComplete);
        Assert.Empty(summary.Rates);
    }

    /// <summary>
    /// Metal counts the same whatever gold costs; cash does not, and the card has to say which rows
    /// will move on the next refresh.
    /// </summary>
    [Fact]
    public void OnlyCash_FloatsWithTheRate()
    {
        var summary = Summary((Ceyrek, 5m), (Hurda14, 2.60m), (Lira, 2_000m), (SilverBar, 100m));

        Assert.True(Row(summary, Lira).FloatsWithRate);
        Assert.False(Row(summary, Ceyrek).FloatsWithRate);
        Assert.False(Row(summary, Hurda14).FloatsWithRate);
        Assert.False(Row(summary, SilverBar).FloatsWithRate);
    }

    [Fact]
    public void AnEmptiedRow_IsDropped()
    {
        var summary = Summary((Ceyrek, 5m), (Hurda14, 0m));

        Assert.Equal(Ceyrek.AssetKey, Assert.Single(summary.Holdings).Asset.AssetKey);
    }

    /// <summary>
    /// The rate line prints the figure the cash was divided by and when it was read, so a jeweler can
    /// see how old the number their drawer is measured by is.
    /// </summary>
    [Fact]
    public void TheRatesTheCashWasValuedAt_TravelWithWhenTheyWereRead()
    {
        var summary = Summary((Lira, 2_000m), (ValuableRef.Cash(SettlementUnit.USD), 50m), (Ceyrek, 1m));

        Assert.Equal(
            [
                new PureGoldRateQuoteDto(DisplayCurrency.TRY, HasAltinTry, ReadAt, PureGoldRateSource.Feed),
                new PureGoldRateQuoteDto(DisplayCurrency.USD, HasAltinUsd, ReadAt, PureGoldRateSource.Feed),
            ],
            summary.Rates
        );
    }

    /// <summary>
    /// <b>A shop's own has fiyatı reaches the card as such.</b> It outranks the feed and stays in force
    /// until its owner changes it, so a drawer measured by one is measured by a decision rather than a
    /// reading — printed without saying which, the two look identical and only one needs revisiting.
    /// </summary>
    [Fact]
    public void AShopsOwnHasFiyati_IsMarkedAsTheShopsOnTheCard()
    {
        var setAt = new DateTimeOffset(2026, 9, 20, 9, 15, 0, TimeSpan.Zero);
        var ownBoard = Board with
        {
            GoldRates = new Dictionary<DisplayCurrency, FineRate>
            {
                [DisplayCurrency.TRY] = new(6_800m, PureGoldRateSource.Shop, setAt),
            },
        };

        var summary = VaultSummaryMapper.Map(
            Vault.OpenDrawer("Çekmece 1", storeId: 1),
            [(Lira, 2_000m)],
            ownBoard,
            lastMovementAt: null
        );

        Assert.Equal(
            [new PureGoldRateQuoteDto(DisplayCurrency.TRY, 6_800m, setAt, PureGoldRateSource.Shop)],
            summary.Rates
        );

        // And the cash is valued at the shop's figure, not the market's: 2.000 ÷ 6.800 = 0,294.
        Assert.Equal(0.294m, summary.TotalPureGold);
    }

    [Fact]
    public void ADrawerWithNoCash_QuotesNoRate()
    {
        Assert.Empty(Summary((Ceyrek, 5m), (SilverBar, 100m)).Rates);
    }

    [Fact]
    public void AnEmptyDrawer_IsCompleteAtZero()
    {
        var summary = Summary();

        Assert.Empty(summary.Holdings);
        Assert.Equal(0m, summary.TotalPureGold);
        Assert.True(summary.IsTotalPureGoldComplete);
        Assert.True(summary.IsTotalPureSilverComplete);
    }

    [Fact]
    public void HoldingsAreListedByKind_CashFirst()
    {
        var summary = Summary(
            (SilverBar, 100m),
            (ValuableRef.ScrapGold(Karat.Karat22), 3m),
            (Hurda14, 2.60m),
            (Ceyrek, 5m),
            (ValuableRef.Cash(SettlementUnit.USD), 50m),
            (Lira, 2_000m)
        );

        Assert.Equal(
            [
                Lira.AssetKey,
                ValuableRef.Cash(SettlementUnit.USD).AssetKey,
                Ceyrek.AssetKey,
                Hurda14.AssetKey,
                ValuableRef.ScrapGold(Karat.Karat22).AssetKey,
                SilverBar.AssetKey,
            ],
            summary.Holdings.Select(h => h.Asset.AssetKey)
        );
    }

    [Fact]
    public void TheDrawersOwnFields_AreCarriedThrough()
    {
        var at = ReadAt.AddHours(-1);
        var summary = VaultSummaryMapper.Map(Vault.OpenDrawer("Çekmece 1", storeId: 4, code: "C1"), [], Board, at);

        Assert.Equal("Çekmece 1", summary.Name);
        Assert.Equal("C1", summary.Code);
        Assert.Equal(4, summary.StoreId);
        Assert.Equal(VaultKind.Drawer, summary.Kind);
        Assert.Equal(at, summary.LastMovementAt);
    }
}
