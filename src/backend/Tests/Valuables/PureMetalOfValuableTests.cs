using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins how much fine <b>gold</b> one line of a valuable carries.
/// </summary>
/// <remarks>
/// <para>Asked on every fiş line that hands metal over, and answered in more than one place it would
/// eventually be answered two ways.</para>
///
/// <para><b>Gold only, because that is all <see cref="PureMetal"/> answers about a valuable.</b> What a
/// drawer or a fiş counts a <i>silver</i> valuable at is <c>FineValuation.Of</c> — the shop's own board
/// rather than the hallmark — and it is pinned by <c>FineValuationTests</c>, including the 999-against-995
/// trap the two marks set for each other. The one silver case left here is the important one: a silver
/// bar carries no gold.</para>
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
            PureGoldGrams = 1.605m,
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
    public void Coins_ComeFromTheCatalogNotFromAKarat()
    {
        // Five çeyrek at the 1,605 has the board settles one at. A Karat cannot answer this — eski and
        // yeni are both 916‰ and traded apart — and neither can weight × fineness: that is the assay
        // (1.606664 g), and the shop's own sarrafiye sheet counts the piece at the board's figure.
        Assert.Equal(8.025m, PureMetal.GoldOf(ValuableRef.Coin(3), 5m, Coins));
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
    public void SilverBar_CarriesNoGold()
    {
        // The trap. Silver is metal and it is not gold, and a line that counted a bar toward the has
        // total would overstate the shop's gold position by the whole silver drawer.
        Assert.Equal(0m, PureMetal.GoldOf(ValuableRef.SilverBar(Karat.Silver999), 100m, Coins));
    }
}
