using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>What a board can carry — the one list the board, its checklist and its validator all read.</summary>
public class PriceScreenCatalogTests
{
    /// <summary>
    /// A kuyumcu's board has no "24 Ayar" row: 24 ayar <i>is</i> gram altın, which the board already carries
    /// as the 24K bar. A second line at the same hallmark, priced as scrap, reads as a second 24 ayar price.
    /// </summary>
    [Fact]
    public async Task TwentyFourKarat_IsGramAltin_NeverAScrapLineOfItsOwn()
    {
        var keys = await KeysAsync();

        Assert.DoesNotContain(ValuableRef.ScrapGold(Karat.Karat24).AssetKey, keys);
        Assert.Contains(ValuableRef.GoldBar(Karat.Karat24).AssetKey, keys);
    }

    /// <summary>The counter still takes 24K in as scrap; only the board has no line for it.</summary>
    [Fact]
    public async Task EveryOtherScrapKarat_StaysOnTheBoard()
    {
        var keys = await KeysAsync();

        foreach (var karat in KaratFineness.GoldKarats.Where(karat => karat != Karat.Karat24))
            Assert.Contains(ValuableRef.ScrapGold(karat).AssetKey, keys);
    }

    private static async Task<HashSet<string>> KeysAsync()
    {
        var catalog = new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty));

        return (await catalog.AllAsync(CancellationToken.None)).Select(line => line.AssetKey).ToHashSet(StringComparer.Ordinal);
    }
}
