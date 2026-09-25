using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>Pins which feed symbols are kilo-quoted, and that nothing else is touched.</summary>
public class FeedUnitsTests
{
    [Theory]
    [InlineData("DS_EURPURE", 120680.000, 120.68)]
    [InlineData("GUMUSUSD", 1961.500, 1.9615)]
    [InlineData("USDKG", 137260.000, 137.26)]
    [InlineData("EURKG", 120190.000, 120.19)]
    public void A_kilo_quoted_symbol_is_divided_by_a_thousand(string symbol, decimal stored, decimal perGram)
    {
        Assert.Equal(perGram, FeedUnits.PerGram(symbol, stored));
    }

    [Theory]
    [InlineData("ALTIN", 6734.23)]
    [InlineData("USDPURE", 138.01)]
    [InlineData("GUMUSTRY", 95.73)]
    [InlineData("KULCEALTIN", 6698.94)]
    // Same DS_ prefix, and not scaled — the scale belongs to the symbol, never to the prefix.
    [InlineData("DS_HAUGTRY", 101.20)]
    public void A_gram_quoted_symbol_is_left_as_stored(string symbol, decimal stored)
    {
        Assert.Equal(stored, FeedUnits.PerGram(symbol, stored));
    }

    [Fact]
    public void A_row_with_no_symbol_is_left_as_stored()
    {
        // Nothing says it is a kilo, and guessing from the magnitude is what the contract refuses.
        Assert.Equal(1.333m, FeedUnits.PerGram(null, 1.333m));
    }

    [Fact]
    public void The_symbol_is_matched_regardless_of_case()
    {
        Assert.Equal(1.96m, FeedUnits.PerGram("gumususd", 1960m));
    }
}
