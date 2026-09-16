using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the one figure a drawer's contents <i>can</i> be totalled into: fine gold.
/// </summary>
/// <remarks>
/// <para>Five çeyrek, 28.25 g of 22K scrap and a 24K bar are three unrelated numbers until each is
/// expressed as grams of fine metal. That total is what a jeweler means by "kasamda ne var", and it is
/// the headline on the drawer screen — so it has to be right, and it has to refuse to include things
/// that are not gold.</para>
///
/// <para>Cash is never folded in. Lira and grams share no scale; a sum over both is a number in no
/// unit at all, and one that looks entirely plausible on a phone.</para>
/// </remarks>
public class VaultHoldingsTests
{
    // Çeyrek ziynet: 1.7540 g at 916‰, counted at the 1,605 has the board settles it at.
    private static readonly GoldCoin Ceyrek = new()
    {
        Id = 3,
        Code = "CEYREK",
        GramWeight = 1.7540m,
        Fineness = 0.916m,
        PureGoldGrams = 1.605m,
    };

    private static readonly Dictionary<int, GoldCoin> Catalog = new() { [Ceyrek.Id] = Ceyrek };

    private static VaultBalance Held(ValuableRef asset, decimal quantity)
    {
        var balance = VaultBalance.Open(vaultId: 1, asset);
        balance.TryApply(
            VaultMovement.Create(
                1,
                asset,
                quantity,
                VaultMovementType.OpeningBalance,
                new VaultMovementContext(DateTimeOffset.UnixEpoch, ActorId: null, ActorFullName: "seed")
            )
        );

        return balance;
    }

    [Fact]
    public void Scrap_ReducesToItsHallmarkFineness()
    {
        // 28.25 g of 22K is 25.877 g of fine gold whatever the shop paid for it — the buy margin is a
        // pricing decision and has no business in a stock figure.
        var holdings = VaultHoldings.Of([Held(ValuableRef.ScrapGold(Karat.Karat22), 28.25m)], Catalog);

        Assert.Equal(25.877m, holdings.PureGoldGrams, precision: 3);
    }

    [Fact]
    public void Coins_ReduceByTheCatalogHas_NotByKarat()
    {
        // A çeyrek's identity is catalog data, and so is the has it counts for. Five of them is 8.025 g
        // — the board's figure, not the 8.033 the metal assays to.
        var holdings = VaultHoldings.Of([Held(ValuableRef.Coin(Ceyrek.Id), 5m)], Catalog);

        Assert.Equal(8.025m, holdings.PureGoldGrams, precision: 3);
    }

    [Fact]
    public void Cash_IsNeverFoldedIntoTheMetalTotal()
    {
        // The bug this test exists for: 12,400 lira quietly becoming 12,400 grams of gold.
        var holdings = VaultHoldings.Of([Held(ValuableRef.Cash(SettlementUnit.TRY), 12_400m)], Catalog);

        Assert.Equal(0m, holdings.PureGoldGrams);
    }

    [Fact]
    public void Silver_IsTotalledApartFromGold()
    {
        var holdings = VaultHoldings.Of([Held(ValuableRef.SilverBar(Karat.Silver999), 100m)], Catalog);

        Assert.Equal(0m, holdings.PureGoldGrams);
        Assert.Equal(99.9m, holdings.PureSilverGrams, precision: 3);
    }

    [Fact]
    public void MixedDrawer_SumsOnlyWhatIsComparable()
    {
        // The drawer from the sales call: 5 çeyrek, 28.25 g of 22K scrap, 12,400 TL.
        VaultBalance[] drawer =
        [
            Held(ValuableRef.Coin(Ceyrek.Id), 5m),
            Held(ValuableRef.ScrapGold(Karat.Karat22), 28.25m),
            Held(ValuableRef.Cash(SettlementUnit.TRY), 12_400m),
        ];

        var holdings = VaultHoldings.Of(drawer, Catalog);

        Assert.Equal(33.902m, holdings.PureGoldGrams, precision: 3);
        Assert.Equal(12_400m, holdings.Cash[SettlementUnit.TRY]);
    }

    [Fact]
    public void Cash_IsKeptApartByCurrency()
    {
        // Lira and dollars share no scale either. Two rows, never one.
        VaultBalance[] drawer =
        [
            Held(ValuableRef.Cash(SettlementUnit.TRY), 12_400m),
            Held(ValuableRef.Cash(SettlementUnit.USD), 300m),
        ];

        var holdings = VaultHoldings.Of(drawer, Catalog);

        Assert.Equal(12_400m, holdings.Cash[SettlementUnit.TRY]);
        Assert.Equal(300m, holdings.Cash[SettlementUnit.USD]);
    }

    [Fact]
    public void ACoinMissingFromTheCatalog_ContributesNothingRatherThanGuessing()
    {
        // A retired or mis-seeded coin must not be silently valued at some default weight — that would
        // put a wrong number under the one figure the jeweler reads first.
        var holdings = VaultHoldings.Of([Held(ValuableRef.Coin(goldCoinId: 999), 5m)], Catalog);

        Assert.Equal(0m, holdings.PureGoldGrams);
    }

    [Fact]
    public void AnEmptyDrawer_TotalsZero()
    {
        var holdings = VaultHoldings.Of([], Catalog);

        Assert.Equal(0m, holdings.PureGoldGrams);
        Assert.Empty(holdings.Cash);
    }
}
