using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins the seeded sarrafiye catalog.
/// </summary>
/// <remarks>
/// <para>These weights are the arithmetic every jeweler in the country knows by heart — a yarım is
/// two çeyrek, a beşibirlik is five ata. A typo in one of them does not throw; it silently misprices
/// every coin tender and misstates the drawer's has total. The relationship assertions below are the
/// guard a bare "value equals 3.5080" cannot be.</para>
///
/// <para>Nominal minted specifications, so weights carry four decimals. The <c>(9,2)</c> gram rule
/// in the backend guide is about scale readings; a mint's specification is not one.</para>
/// </remarks>
public class GoldCoinCatalogTests
{
    private static GoldCoin Coin(string code) => Assert.Single(GoldCoinCatalog.All, c => c.Code == code);

    [Theory]
    // Every coin the Nasip call names, in the order the jeweler listed them. Both mintages, because
    // the tenant buys and sells both.
    [InlineData(GoldCoinCatalog.CeyrekEski)]
    [InlineData(GoldCoinCatalog.CeyrekYeni)]
    [InlineData(GoldCoinCatalog.YarimEski)]
    [InlineData(GoldCoinCatalog.YarimYeni)]
    [InlineData(GoldCoinCatalog.TamEski)]
    [InlineData(GoldCoinCatalog.TamYeni)]
    [InlineData(GoldCoinCatalog.AtaEski)]
    [InlineData(GoldCoinCatalog.AtaYeni)]
    [InlineData(GoldCoinCatalog.BesibirlikEski)]
    [InlineData(GoldCoinCatalog.BesibirlikYeni)]
    public void Catalog_CarriesEveryCoinTheCounterAsksFor(string code)
    {
        Assert.Equal(code, Coin(code).Code);
    }

    [Theory]
    [InlineData(GoldCoinCatalog.CeyrekEski, GoldCoinCatalog.CeyrekYeni)]
    [InlineData(GoldCoinCatalog.YarimEski, GoldCoinCatalog.YarimYeni)]
    [InlineData(GoldCoinCatalog.TamEski, GoldCoinCatalog.TamYeni)]
    [InlineData(GoldCoinCatalog.AtaEski, GoldCoinCatalog.AtaYeni)]
    [InlineData(GoldCoinCatalog.GremseEski, GoldCoinCatalog.GremseYeni)]
    [InlineData(GoldCoinCatalog.BesibirlikEski, GoldCoinCatalog.BesibirlikYeni)]
    public void TheTwoMintages_WeighExactlyTheSame(string eski, string yeni)
    {
        // Eski and yeni are the same coin from a different striking. They are separate rows because the
        // market trades them 0.3%–1.9% apart, so a tenant sets its own multipliers per mintage. What they
        // must never differ on is the metal: a weight or a has difference here is a claim about gold
        // that is not there.
        Assert.Equal(Coin(eski).GramWeight, Coin(yeni).GramWeight);
        Assert.Equal(Coin(eski).Fineness, Coin(yeni).Fineness);
        Assert.Equal(Coin(eski).PureGoldGrams, Coin(yeni).PureGoldGrams);
    }

    [Fact]
    public void EveryCoin_Is22Karat()
    {
        // Turkey mints its ziynet and cumhuriyet series at 916‰. A coin at another fineness would be
        // a different product and needs its own catalog row, not a silent edit to one of these.
        Assert.All(GoldCoinCatalog.All, c => Assert.Equal(0.916m, c.Fineness));
    }

    [Fact]
    public void ZiynetSeries_ScalesFromTheCeyrek()
    {
        var ceyrek = Coin(GoldCoinCatalog.CeyrekYeni).GramWeight;

        Assert.Equal(ceyrek * 2, Coin(GoldCoinCatalog.YarimYeni).GramWeight);
        Assert.Equal(ceyrek * 4, Coin(GoldCoinCatalog.TamYeni).GramWeight);
    }

    [Fact]
    public void CumhuriyetSeries_ScalesFromTheAta()
    {
        var ata = Coin(GoldCoinCatalog.AtaYeni).GramWeight;

        Assert.Equal(ata * 2.5m, Coin(GoldCoinCatalog.GremseYeni).GramWeight);
        Assert.Equal(ata * 5, Coin(GoldCoinCatalog.BesibirlikYeni).GramWeight);
    }

    [Fact]
    public void OttomanCoins_WeighTheSameAsTheAta()
    {
        var ata = Coin(GoldCoinCatalog.AtaYeni).GramWeight;

        Assert.Equal(ata, Coin(GoldCoinCatalog.Resat).GramWeight);
        Assert.Equal(ata, Coin(GoldCoinCatalog.Hamit).GramWeight);
    }

    [Fact]
    public void Ceyrek_CountsForWhatTheBoardSaysItDoes()
    {
        // 1,605 — the market's figure, and deliberately not the 1.606664 g its metal assays to. Every
        // tenant counts, quotes and settles a çeyrek on the board; a drawer that booked the assay would
        // disagree with the tenant's own sarrafiye sheet on every piece it holds.
        Assert.Equal(1.605m, Coin(GoldCoinCatalog.CeyrekYeni).PureGoldGrams);
    }

    [Fact]
    public void TheZiynetSeries_ScalesItsHasFromTheCeyrek()
    {
        // The board scales these exactly: a yarım is two çeyrek and a tam is four, in has as in weight.
        var ceyrek = Coin(GoldCoinCatalog.CeyrekYeni).PureGoldGrams;

        Assert.Equal(ceyrek * 2, Coin(GoldCoinCatalog.YarimYeni).PureGoldGrams);
        Assert.Equal(ceyrek * 4, Coin(GoldCoinCatalog.TamYeni).PureGoldGrams);
    }

    [Fact]
    public void TheBesibirlik_DoesNotScaleFromTheAta()
    {
        // 33,049 rather than the 33,050 five ata would give. A one-milyem quirk of the board, and the
        // reason the has figures are a table rather than arithmetic over the weights.
        Assert.Equal(33.049m, Coin(GoldCoinCatalog.BesibirlikYeni).PureGoldGrams);
        Assert.NotEqual(
            Coin(GoldCoinCatalog.AtaYeni).PureGoldGrams * 5,
            Coin(GoldCoinCatalog.BesibirlikYeni).PureGoldGrams
        );
    }

    [Fact]
    public void EveryCoin_CountsForSomething()
    {
        Assert.All(GoldCoinCatalog.All, c => Assert.True(c.PureGoldGrams > 0, $"{c.Code} counts for no has"));
    }

    [Fact]
    public void TheHasFigure_SitsWithinAMilyemOfTheAssay()
    {
        // The board is a rounding of the assay, either way — a çeyrek counts for 1,605 against 1,606664
        // and an ata for 6,610 against 6,609856. Within a milyem or two it is the market's convention;
        // further than that it is a typo in the table, which prices and books every piece of that coin
        // wrongly with nothing on screen saying so.
        Assert.All(
            GoldCoinCatalog.All,
            c =>
                Assert.True(
                    Math.Abs(c.PureGoldGrams - (c.GramWeight * c.Fineness)) < 0.002m * c.GramWeight,
                    $"{c.Code} counts for {c.PureGoldGrams} against an assay of {c.GramWeight * c.Fineness}"
                )
        );
    }

    [Fact]
    public void Codes_AreUnique()
    {
        // Code is the sync key for the seeder and drives the i18n key. A duplicate silently makes one
        // row unreachable.
        var codes = GoldCoinCatalog.All.Select(c => c.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void DisplayOrder_IsUniqueAndStartsAtOne()
    {
        var orders = GoldCoinCatalog.All.Select(c => c.DisplayOrder).OrderBy(o => o).ToList();

        Assert.Equal(Enumerable.Range(1, GoldCoinCatalog.All.Count), orders);
    }

    [Fact]
    public void EveryCoin_StartsActive()
    {
        Assert.All(GoldCoinCatalog.All, c => Assert.True(c.IsActive));
    }

    [Fact]
    public void EveryCoin_HasAPositiveWeight()
    {
        Assert.All(GoldCoinCatalog.All, c => Assert.True(c.GramWeight > 0, $"{c.Code} weighs nothing"));
    }
}
