using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the one figure a drawer's contents <i>can</i> be totalled into: the has the tenant counts them at.
/// </summary>
/// <remarks>
/// <para>Five çeyrek, 28.25 g of 22K scrap and a 24K bar are three unrelated numbers until each is
/// expressed in has. That total is the drawer half of Varlıklarım — so it has to be right, it has to
/// refuse to include things that are not gold, and it has to agree with what a fiş counted the same
/// valuables at.</para>
///
/// <para><b>Which is why the board is the argument and the catalog is not.</b> The fixture's tenant counts
/// 22 ayar at 900 milyem where the metal assays to 916, and a çeyrek at 1,610 where the market settles it
/// at 1,605 — so every figure below would come back different if this fold reached past the board to
/// either default. That is the whole point: the Kasa card, a transfer and a fiş read those same two rows,
/// and this screen used to read neither.</para>
///
/// <para>Cash is never folded in. Lira and grams share no scale; a sum over both is a number in no
/// unit at all, and one that looks entirely plausible on a phone.</para>
/// </remarks>
public class VaultHoldingsTests
{
    private const int CeyrekId = 3;

    /// <summary>This tenant's own figures — deliberately neither default.</summary>
    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>(),
        SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
        FineConversions = Boards.Conversions(
            scrap: new Dictionary<Karat, decimal> { [Karat.Karat22] = 0.900m },
            coins: new Dictionary<int, decimal> { [CeyrekId] = 1.610m }
        ),
    };

    [Fact]
    public void Scrap_ReducesToTheTenantsOwnHasMilyemi()
    {
        // 28.25 g of 22K at this tenant's 900 milyem is 25.425 g of has — not the 25.877 the metal assays
        // to, and not the buy margin either, which is a pricing decision with no business in a stock
        // figure. The spread between 900 and 916 is what the tenant earns the moment the chain crosses the
        // counter, and the fiş books exactly this side of it.
        var holdings = VaultHoldings.Of([(ValuableRef.Gold(Karat.Karat22), 28.25m)], Board);

        Assert.Equal(25.425m, holdings.FineGoldGrams, precision: 3);
    }

    [Fact]
    public void Scrap_FallsBackToTheHallmark_WhenTheTenantHasSetNoMilyem()
    {
        // The board answers the hallmark for a purity nobody configured, so a tenant that has set nothing
        // counts its metal at what it is — it earns nothing, and it never trades at an accidental loss.
        var holdings = VaultHoldings.Of([(ValuableRef.Gold(Karat.Karat14), 10m)], Board);

        Assert.Equal(10m * Karat.Karat14.GetFineness(), holdings.FineGoldGrams, precision: 3);
    }

    [Fact]
    public void Coins_ReduceByTheTenantsOwnCarpan_NotByKarat()
    {
        // A çeyrek's has is a figure the tenant sets: five at 1,610 is 8.050 g — not the catalog's 8.025,
        // and not the 8.033 the metal assays to.
        var holdings = VaultHoldings.Of([(ValuableRef.Coin(CeyrekId), 5m)], Board);

        Assert.Equal(8.050m, holdings.FineGoldGrams, precision: 3);
    }

    [Fact]
    public void Cash_IsNeverFoldedIntoTheMetalTotal()
    {
        // The bug this test exists for: 12,400 lira quietly becoming 12,400 grams of gold.
        var holdings = VaultHoldings.Of([(ValuableRef.Cash(SettlementUnit.TRY), 12_400m)], Board);

        Assert.Equal(0m, holdings.FineGoldGrams);
    }

    [Fact]
    public void Silver_IsTotalledApartFromGold()
    {
        var holdings = VaultHoldings.Of([(ValuableRef.SilverBar(Karat.Silver999), 100m)], Board);

        Assert.Equal(0m, holdings.FineGoldGrams);
        Assert.Equal(99.9m, holdings.FineSilverGrams, precision: 3);
    }

    [Fact]
    public void MixedDrawer_SumsOnlyWhatIsComparable()
    {
        // The drawer from the sales call: 5 çeyrek, 28.25 g of 22K scrap, 12,400 TL.
        (ValuableRef Asset, decimal Quantity)[] drawer =
        [
            (ValuableRef.Coin(CeyrekId), 5m),
            (ValuableRef.Gold(Karat.Karat22), 28.25m),
            (ValuableRef.Cash(SettlementUnit.TRY), 12_400m),
        ];

        var holdings = VaultHoldings.Of(drawer, Board);

        // 5 × 1,610 + 28,25 × 0,900 = 8,050 + 25,425.
        Assert.Equal(33.475m, holdings.FineGoldGrams, precision: 3);
        Assert.Equal(12_400m, holdings.Cash[SettlementUnit.TRY]);
    }

    [Fact]
    public void Cash_IsKeptApartByCurrency()
    {
        // Lira and dollars share no scale either. Two rows, never one.
        (ValuableRef Asset, decimal Quantity)[] drawer =
        [
            (ValuableRef.Cash(SettlementUnit.TRY), 12_400m),
            (ValuableRef.Cash(SettlementUnit.USD), 300m),
        ];

        var holdings = VaultHoldings.Of(drawer, Board);

        Assert.Equal(12_400m, holdings.Cash[SettlementUnit.TRY]);
        Assert.Equal(300m, holdings.Cash[SettlementUnit.USD]);
    }

    [Fact]
    public void ACoinMissingFromTheBoard_ContributesNothingRatherThanGuessing()
    {
        // A retired or mis-seeded coin must not be silently valued at some default weight — that would
        // put a wrong number under the one figure the jeweler reads first. `FineValuation` answers
        // Unvalued for it, and an unvalued row adds nothing.
        var holdings = VaultHoldings.Of([(ValuableRef.Coin(goldCoinId: 999), 5m)], Board);

        Assert.Equal(0m, holdings.FineGoldGrams);

        // And the gold total says it is short, rather than reading as a whole figure that is smaller —
        // the silver one, which the coin never touched, stays whole.
        Assert.False(holdings.IsFineGoldComplete);
        Assert.True(holdings.IsFineSilverComplete);
    }

    [Fact]
    public void AnEmptyDrawer_TotalsZero()
    {
        var holdings = VaultHoldings.Of([], Board);

        Assert.Equal(0m, holdings.FineGoldGrams);
        Assert.True(holdings.IsFineGoldComplete);
        Assert.Empty(holdings.Cash);
    }
}
