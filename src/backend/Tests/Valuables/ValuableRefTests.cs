using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins <see cref="ValuableRef"/> — the single vocabulary for "a countable thing of value" shared by
/// vault balances, vault movements and sale tenders.
/// </summary>
/// <remarks>
/// Every kind carries a different discriminator (cash a currency, gold a karat, a minted coin a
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
    public void Gold_CarriesOnlyThePurity()
    {
        var gold = ValuableRef.Gold(Karat.Karat22);

        Assert.Equal(ValuableKind.Gold, gold.Kind);
        Assert.Equal(Karat.Karat22, gold.Purity);
        Assert.Null(gold.Currency);
        Assert.Null(gold.GoldCoinId);
    }

    [Fact]
    public void SilverBar_CarriesOnlyThePurity()
    {
        var bar = ValuableRef.SilverBar(Karat.Silver999);

        Assert.Equal(ValuableKind.SilverBar, bar.Kind);
        Assert.Equal(Karat.Silver999, bar.Purity);
        Assert.Null(bar.Currency);
        Assert.Null(bar.GoldCoinId);
        Assert.True(bar.IsValid());
    }

    [Theory]
    [InlineData(Karat.Silver800)]
    [InlineData(Karat.Silver835)]
    [InlineData(Karat.Silver925)]
    public void SilverBar_ExistsAt999Only(Karat purity)
    {
        // Sterling reaches the counter as jewelry, which already has a home. There is no 925 ingot
        // market to price one against — the provider quotes a single silver instrument.
        Assert.False(ValuableRef.SilverBar(purity).IsValid());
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
    [InlineData(ValuableKind.Gold)]
    [InlineData(ValuableKind.GoldJewelry)]
    public void GoldKinds_RejectASilverPurity(ValuableKind kind)
    {
        var invalid = new ValuableRef
        {
            Kind = kind,
            Purity = Karat.Silver925,
        };

        Assert.False(invalid.IsValid());
    }

    /// <summary>
    /// Gold is one kind at every karat — the shop's own milyem prices any hallmark — and none of the silver ones.
    /// </summary>
    [Fact]
    public void Gold_TakesEveryGoldHallmark_AndNoSilverOne()
    {
        Assert.All(KaratFineness.GoldKarats, purity => Assert.True(ValuableRef.Gold(purity).IsValid()));
        Assert.All(KaratFineness.SilverKarats, purity => Assert.False(ValuableRef.Gold(purity).IsValid()));
    }

    [Fact]
    public void SilverBar_RejectsTheGoldMarkThatReadsLikeIt()
    {
        // 24K and 999 sit in one enum and read alike on a stamp; a silver bar at 24K is a gold rule
        // applied to silver.
        var invalid = new ValuableRef { Kind = ValuableKind.SilverBar, Purity = Karat.Karat24 };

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
            ValuableRef.Gold(Karat.Karat21),
            ValuableRef.Gold(Karat.Karat24),
            ValuableRef.SilverBar(Karat.Silver999),
            ValuableRef.GoldJewelry(Karat.Karat18),
            ValuableRef.Coin(1),
        ];

        Assert.All(refs, r => Assert.True(r.IsValid(), $"{r.AssetKey} should be valid"));
    }

    [Fact]
    public void AssetKey_IsDistinctPerKindAndDiscriminator()
    {
        // The key groups a drawer's rows and addresses them in API payloads, so two different
        // valuables must never collapse onto one string — 22K gold and 22K jewellery least of all.
        string[] keys =
        [
            ValuableRef.Cash(SettlementUnit.TRY).AssetKey,
            ValuableRef.Cash(SettlementUnit.USD).AssetKey,
            ValuableRef.Gold(Karat.Karat22).AssetKey,
            ValuableRef.Gold(Karat.Karat24).AssetKey,
            // Unbarcoded jewellery at a hallmark gold already holds: two valuables.
            ValuableRef.GoldJewelry(Karat.Karat22).AssetKey,
            ValuableRef.GoldJewelry(Karat.Karat18).AssetKey,
            ValuableRef.SilverBar(Karat.Silver999).AssetKey,
            ValuableRef.Coin(1).AssetKey,
            ValuableRef.Coin(2).AssetKey,
        ];

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    [Fact]
    public void AssetKey_ReadsAsKindAndDiscriminator()
    {
        Assert.Equal("CASH:TRY", ValuableRef.Cash(SettlementUnit.TRY).AssetKey);
        Assert.Equal("GOLD:22", ValuableRef.Gold(Karat.Karat22).AssetKey);
        Assert.Equal("GOLD:24", ValuableRef.Gold(Karat.Karat24).AssetKey);
        Assert.Equal("SBAR:999", ValuableRef.SilverBar(Karat.Silver999).AssetKey);
        Assert.Equal("JEWEL:18", ValuableRef.GoldJewelry(Karat.Karat18).AssetKey);
        Assert.Equal("COIN:7", ValuableRef.Coin(7).AssetKey);
    }

    /// <summary>
    /// Unbarcoded jewellery is made at every alloyed gold hallmark — and it is gold: a silver hallmark
    /// describes nothing a drawer can hold under this kind, and 24 ayar is gram altın, never a piece of
    /// jewellery to label out of a delivery.
    /// </summary>
    [Fact]
    public void GoldJewelry_TakesEveryAlloyedGoldHallmark_NeitherGramGoldNorSilver()
    {
        Assert.All(KaratFineness.AlloyedGoldKarats, purity => Assert.True(ValuableRef.GoldJewelry(purity).IsValid()));
        Assert.False(ValuableRef.GoldJewelry(KaratFineness.GramGoldKarat).IsValid());
        Assert.All(KaratFineness.SilverKarats, purity => Assert.False(ValuableRef.GoldJewelry(purity).IsValid()));
    }

    [Fact]
    public void AlloyedGoldKarats_AreEveryGoldHallmarkBelowGramGold()
    {
        Assert.DoesNotContain(KaratFineness.GramGoldKarat, (IReadOnlySet<Karat>)KaratFineness.AlloyedGoldKarats);
        Assert.Equal(KaratFineness.GoldKarats.Count - 1, KaratFineness.AlloyedGoldKarats.Count);
        Assert.All(
            KaratFineness.AlloyedGoldKarats,
            purity => Assert.Contains(purity, (IReadOnlySet<Karat>)KaratFineness.GoldKarats)
        );
    }

    /// <summary>
    /// A valid valuable, and still not one the counter trades: the two questions are separate, and the
    /// fiş and its quote ask the second.
    /// </summary>
    [Fact]
    public void GoldJewelry_IsTheOneKindOffTheCounter()
    {
        Assert.All(
            Enum.GetValues<ValuableKind>(),
            kind => Assert.Equal(kind is not ValuableKind.GoldJewelry, kind.IsOnTheCounter())
        );
    }

    [Fact]
    public void Refs_WithTheSameShape_AreEqual()
    {
        // Value equality is what lets a tender line find its matching drawer balance.
        Assert.Equal(ValuableRef.Gold(Karat.Karat22), ValuableRef.Gold(Karat.Karat22));
        Assert.NotEqual(ValuableRef.Gold(Karat.Karat22), ValuableRef.Gold(Karat.Karat24));
        Assert.NotEqual(ValuableRef.Gold(Karat.Karat22), ValuableRef.GoldJewelry(Karat.Karat22));
    }
}
