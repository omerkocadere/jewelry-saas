using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins pure-metal ("has") conversion — the unit every gold quantity in the system reduces to.
/// </summary>
/// <remarks>
/// <para>A jeweler's books balance in has grams, not in pieces: 5 çeyrek, 28.25 g of 22K scrap and a
/// 24K bar are only comparable once each is expressed as grams of fine gold. Sale documents, vault
/// balances and current-account balances all lean on this.</para>
///
/// <para><b>Nominal fineness, never a buying rate.</b> 28.25 g of 22K <i>is</i> 25.877 g of fine
/// gold regardless of what the shop pays for it. The margin a jeweler takes by buying scrap under
/// its hallmark is a pricing decision and lives in the valuation service — folding it in here would
/// make the stock ledger disagree with physics.</para>
/// </remarks>
public class PureMetalTests
{
    [Theory]
    [InlineData(Karat.Karat8, 100, 33.3)]
    [InlineData(Karat.Karat14, 100, 58.5)]
    [InlineData(Karat.Karat18, 100, 75.0)]
    [InlineData(Karat.Karat21, 100, 87.5)]
    [InlineData(Karat.Karat22, 100, 91.6)]
    [InlineData(Karat.Karat24, 100, 99.5)] // 995‰ — "24 ayar" on a Turkish counter, not the 999.9 refinery figure.
    [InlineData(Karat.Silver925, 100, 92.5)]
    [InlineData(Karat.Silver999, 100, 99.9)] // Fine silver is genuinely 999, four milyem above 24K gold.
    public void Grams_ScalesWeightByNominalFineness(Karat purity, decimal weight, decimal expected)
    {
        Assert.Equal(expected, PureMetal.Grams(purity, weight));
    }

    [Fact]
    public void Grams_MatchesTheSalesReportConvention()
    {
        // The sales report computes NetWeight × fineness inline. This helper must agree with it to
        // the last digit, or vault totals and report totals drift apart on the same metal.
        Assert.Equal(28.25m * KaratFineness.Karat22Fineness, PureMetal.Grams(Karat.Karat22, 28.25m));
    }

    [Fact]
    public void Grams_DoesNotRound()
    {
        // Rounding belongs at the display or storage edge, not here: rounding every intermediate
        // conversion and then summing is how a day's ledger ends up off by a tenth of a gram.
        Assert.Equal(0.916m * 0.33m, PureMetal.Grams(Karat.Karat22, 0.33m));
    }

    [Fact]
    public void Grams_OfNothing_IsZero()
    {
        Assert.Equal(0m, PureMetal.Grams(Karat.Karat22, 0m));
    }

    [Theory]
    // Çeyrek ziynet: 1.7540 g at 916‰.
    [InlineData(1.7540, 0.916, 1, 1.606664)]
    // Two of them — what the customer in the Nasip call handed over.
    [InlineData(1.7540, 0.916, 2, 3.213328)]
    // Beşibirlik: five full coins.
    [InlineData(36.080, 0.916, 1, 33.049280)]
    public void Grams_ForCoins_MultipliesWeightFinenessAndCount(
        decimal gramWeight,
        decimal fineness,
        decimal count,
        decimal expected
    )
    {
        Assert.Equal(expected, PureMetal.Grams(gramWeight, fineness, count));
    }

    [Fact]
    public void Grams_ForCoins_DefaultsToASingleCoin()
    {
        Assert.Equal(PureMetal.Grams(1.7540m, 0.916m, 1m), PureMetal.Grams(1.7540m, 0.916m));
    }
}
