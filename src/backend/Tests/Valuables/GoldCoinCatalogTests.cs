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
    // the shop buys and sells both.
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
        // Eski and yeni are the same coin from a different striking. The market prices them 0.3%–1.9%
        // apart and that gap is entirely premium — TenantCoinPremium's job. A weight difference here
        // would move the has total too, which is a claim about metal that is not there.
        Assert.Equal(Coin(eski).GramWeight, Coin(yeni).GramWeight);
        Assert.Equal(Coin(eski).Fineness, Coin(yeni).Fineness);
    }

    [Fact]
    public void SupersededCodes_AreNotStillInTheCatalog()
    {
        // The mintage-less originals. Listing one in both places would have the seeder add it and
        // deactivate it on the same pass.
        var codes = GoldCoinCatalog.All.Select(c => c.Code).ToHashSet();

        Assert.DoesNotContain(GoldCoinCatalog.Superseded, codes.Contains);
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
    public void Ceyrek_HoldsTheExpectedFineGold()
    {
        // 1.7540 g × 0.916 — the number the two-çeyrek tender in the Nasip call has to price off.
        Assert.Equal(1.606664m, Coin(GoldCoinCatalog.CeyrekYeni).PureGoldGrams);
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
