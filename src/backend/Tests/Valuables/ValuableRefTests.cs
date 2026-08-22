using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins <see cref="ValuableRef"/> — the single vocabulary for "a countable thing of value" shared by
/// vault balances, vault movements and sale tenders.
/// </summary>
/// <remarks>
/// Every kind carries a different discriminator (cash a currency, scrap a karat, a minted coin a
/// catalog id) and exactly one of them may be set. Without that invariant a row can claim to be
/// 22K US dollars, and nothing downstream — pricing, has conversion, the drawer count — has a
/// sensible answer for it.
/// </remarks>
public class ValuableRefTests
{
    [Fact]
    public void Cash_CarriesOnlyTheCurrency()
    {
        var cash = ValuableRef.Cash(SettlementUnit.TRY);

        Assert.Equal(ValuableKind.Cash, cash.Kind);
        Assert.Equal(SettlementUnit.TRY, cash.Currency);
        Assert.Null(cash.Purity);
        Assert.Null(cash.GoldCoinId);
    }

    [Fact]
    public void ScrapGold_CarriesOnlyThePurity()
    {
        var scrap = ValuableRef.ScrapGold(Karat.Karat22);

        Assert.Equal(ValuableKind.ScrapGold, scrap.Kind);
        Assert.Equal(Karat.Karat22, scrap.Purity);
        Assert.Null(scrap.Currency);
        Assert.Null(scrap.GoldCoinId);
    }

    [Fact]
    public void Coin_CarriesOnlyTheCatalogId()
    {
        var coin = ValuableRef.Coin(7);

        Assert.Equal(ValuableKind.GoldCoin, coin.Kind);
        Assert.Equal(7, coin.GoldCoinId);
        Assert.Null(coin.Currency);
        Assert.Null(coin.Purity);
    }

    [Theory]
    [InlineData(ValuableKind.ScrapGold)]
    [InlineData(ValuableKind.GoldBar)]
    public void GoldKinds_RejectASilverPurity(ValuableKind kind)
    {
        var invalid = new ValuableRef
        {
            Kind = kind,
            Purity = Karat.Silver925,
        };

        Assert.False(invalid.IsValid());
    }

    [Fact]
    public void ScrapSilver_RejectsAGoldPurity()
    {
        var invalid = new ValuableRef { Kind = ValuableKind.ScrapSilver, Purity = Karat.Karat22 };

        Assert.False(invalid.IsValid());
    }

    [Fact]
    public void Cash_RejectsAMetalSettlementUnit()
    {
        // PureGoldGram is a unit a current account balances in, never a banknote in a drawer.
        var invalid = new ValuableRef { Kind = ValuableKind.Cash, Currency = SettlementUnit.PureGoldGram };

        Assert.False(invalid.IsValid());
    }

    [Fact]
    public void EveryKind_RejectsASecondDiscriminator()
    {
        var invalid = new ValuableRef
        {
            Kind = ValuableKind.Cash,
            Currency = SettlementUnit.TRY,
            Purity = Karat.Karat22,
        };

        Assert.False(invalid.IsValid());
    }

    [Fact]
    public void EveryFactory_ProducesAValidRef()
    {
        ValuableRef[] refs =
        [
            ValuableRef.Cash(SettlementUnit.GBP),
            ValuableRef.ScrapGold(Karat.Karat21),
            ValuableRef.GoldBar(Karat.Karat24),
            ValuableRef.ScrapSilver(Karat.Silver925),
            ValuableRef.Coin(1),
        ];

        Assert.All(refs, r => Assert.True(r.IsValid(), $"{r.AssetKey} should be valid"));
    }

    [Fact]
    public void AssetKey_IsDistinctPerKindAndDiscriminator()
    {
        // The key groups a drawer's rows and addresses them in API payloads, so two different
        // valuables must never collapse onto one string — 22K scrap and a 22K bar least of all.
        string[] keys =
        [
            ValuableRef.Cash(SettlementUnit.TRY).AssetKey,
            ValuableRef.Cash(SettlementUnit.USD).AssetKey,
            ValuableRef.ScrapGold(Karat.Karat22).AssetKey,
            ValuableRef.GoldBar(Karat.Karat22).AssetKey,
            ValuableRef.ScrapSilver(Karat.Silver925).AssetKey,
            ValuableRef.Coin(1).AssetKey,
            ValuableRef.Coin(2).AssetKey,
        ];

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    [Fact]
    public void AssetKey_ReadsAsKindAndDiscriminator()
    {
        Assert.Equal("CASH:TRY", ValuableRef.Cash(SettlementUnit.TRY).AssetKey);
        Assert.Equal("SCRAP:22", ValuableRef.ScrapGold(Karat.Karat22).AssetKey);
        Assert.Equal("BAR:24", ValuableRef.GoldBar(Karat.Karat24).AssetKey);
        Assert.Equal("SLVR:925", ValuableRef.ScrapSilver(Karat.Silver925).AssetKey);
        Assert.Equal("COIN:7", ValuableRef.Coin(7).AssetKey);
    }

    [Fact]
    public void Refs_WithTheSameShape_AreEqual()
    {
        // Value equality is what lets a tender line find its matching drawer balance.
        Assert.Equal(ValuableRef.ScrapGold(Karat.Karat22), ValuableRef.ScrapGold(Karat.Karat22));
        Assert.NotEqual(ValuableRef.ScrapGold(Karat.Karat22), ValuableRef.GoldBar(Karat.Karat22));
    }
}
