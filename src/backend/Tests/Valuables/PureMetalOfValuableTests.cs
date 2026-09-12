using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins how much fine metal one line of a valuable carries.
/// </summary>
/// <remarks>
/// Asked on every drawer balance, every fiş line and every current-account conversion. Answered in
/// more than one place it would eventually be answered two ways, and a drawer whose has total
/// disagrees with the documents that filled it is a morning nobody can close.
/// </remarks>
public class PureMetalOfValuableTests
{
    private static readonly Dictionary<int, GoldCoin> Coins = new()
    {
        [3] = new GoldCoin
        {
            Id = 3,
            Code = GoldCoinCatalog.CeyrekYeni,
            GramWeight = 1.7540m,
            Fineness = 0.916m,
        },
    };

    [Fact]
    public void ScrapGold_IsItsWeightAtNominalFineness()
    {
        // 28.25 g of 22K. Nominal, not the ~890 the shop pays — what is in the drawer is physics.
        Assert.Equal(25.877m, PureMetal.GoldOf(ValuableRef.ScrapGold(Karat.Karat22), 28.25m, Coins));
    }

    [Fact]
    public void At24Karat_ABarAndScrapWeighTheSame_AndBothAt995()
    {
        // "24 ayar" is 995 on a Turkish counter whatever shape the metal is in; 999.9 is a refinery
        // reference nothing trades at here. The two ran apart for a fortnight — bar 995, scrap 999.9
        // — and that split is what let a drawer and the fiş that filled it disagree about the same ten
        // grams. Settled 2026-09-02; the equality below is the half that must never come apart again.
        var bar = PureMetal.GoldOf(ValuableRef.GoldBar(Karat.Karat24), 10m, Coins);
        var scrap = PureMetal.GoldOf(ValuableRef.ScrapGold(Karat.Karat24), 10m, Coins);

        Assert.Equal(9.950m, bar);
        Assert.Equal(bar, scrap);
    }

    [Fact]
    public void FineSilver_IsStill999_ThoughItsMarkLooksLikeGolds()
    {
        // Silver999 and Karat24 sit in one enum and read alike; they are four milyem apart. Routing a
        // silver ingot through the gold rule would shave that off every bar in the drawer.
        Assert.Equal(9.990m, PureMetal.SilverOf(ValuableRef.SilverBar(Karat.Silver999), 10m));
    }

    [Fact]
    public void Coins_ComeFromTheCatalogNotFromAKarat()
    {
        // Five çeyrek: 1.7540 × 0.916 × 5. A çeyrek's weight is catalog data, so a Karat cannot answer
        // this — eski and yeni are both 916‰ and priced apart.
        Assert.Equal(8.03332m, PureMetal.GoldOf(ValuableRef.Coin(3), 5m, Coins));
    }

    [Fact]
    public void ACoinMissingFromTheCatalog_CarriesNoGold()
    {
        // Not an exception: the handler has already refused an unknown coin, and a throw here would
        // turn a stale read into a 500 on a screen the seller can do nothing about. Zero is the
        // honest answer for a piece whose weight nobody knows.
        Assert.Equal(0m, PureMetal.GoldOf(ValuableRef.Coin(999), 5m, Coins));
    }

    [Fact]
    public void Cash_CarriesNoGold()
    {
        Assert.Equal(0m, PureMetal.GoldOf(ValuableRef.Cash(SettlementUnit.TRY), 12_400m, Coins));
    }

    [Fact]
    public void SilverScrap_CarriesNoGold()
    {
        // The trap. Silver is metal and it is not gold, and a line that counted 925 scrap toward the
        // has total would overstate the shop's gold position by the whole silver drawer.
        Assert.Equal(0m, PureMetal.GoldOf(ValuableRef.ScrapSilver(Karat.Silver925), 100m, Coins));
    }

    [Fact]
    public void SilverScrap_IsWeighedByTheSilverAnswer()
    {
        Assert.Equal(92.5m, PureMetal.SilverOf(ValuableRef.ScrapSilver(Karat.Silver925), 100m));
    }

    [Fact]
    public void Gold_CarriesNoSilver()
    {
        Assert.Equal(0m, PureMetal.SilverOf(ValuableRef.ScrapGold(Karat.Karat22), 28.25m));
    }

    [Fact]
    public void SilverBar_IsWeighedAtItsOwnHallmark()
    {
        // 999, not the 995 a certified *gold* ingot is stamped at. Routing silver through the gold
        // bar rule would shave four milyem off every ingot the drawer holds.
        Assert.Equal(99.9m, PureMetal.SilverOf(ValuableRef.SilverBar(Karat.Silver999), 100m));
    }

    [Fact]
    public void SilverBar_CarriesNoGold()
    {
        Assert.Equal(0m, PureMetal.GoldOf(ValuableRef.SilverBar(Karat.Silver999), 100m, Coins));
    }
}
