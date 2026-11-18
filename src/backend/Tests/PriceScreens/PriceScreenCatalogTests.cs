using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>What a board can carry — the one list the board, its checklist and its validator all read.</summary>
public class PriceScreenCatalogTests
{
    private static readonly string[] EveryMintage =
    [
        GoldCoinCatalog.CeyrekEski,
        GoldCoinCatalog.CeyrekYeni,
        GoldCoinCatalog.YarimEski,
        GoldCoinCatalog.YarimYeni,
        GoldCoinCatalog.TamEski,
        GoldCoinCatalog.TamYeni,
        GoldCoinCatalog.AtaEski,
        GoldCoinCatalog.AtaYeni,
        GoldCoinCatalog.GremseEski,
        GoldCoinCatalog.GremseYeni,
        GoldCoinCatalog.BesibirlikEski,
        GoldCoinCatalog.BesibirlikYeni,
        GoldCoinCatalog.Resat,
        GoldCoinCatalog.Hamit,
    ];

    /// <summary>
    /// Gold is one line per karat, and gram altın is the 24K one — not a second line beside a "24 Ayar". Every
    /// karat is on the list, so a tenant can put 18 ayar on its wall by ticking it.
    /// </summary>
    [Fact]
    public async Task EveryKaratOfGold_IsALine_AndGramAltinIsTheTwentyFourKaratOne()
    {
        var gold = (await KeysAsync()).Where(key => key.StartsWith("GOLD:", StringComparison.Ordinal)).ToHashSet();

        Assert.Equal(KaratFineness.GoldKarats.Select(karat => ValuableRef.Gold(karat).AssetKey).ToHashSet(), gold);
        Assert.Contains(ValuableRef.Gold(KaratFineness.GramGoldKarat).AssetKey, gold);
    }

    [Fact]
    public async Task EveryMintageButResatAndHamit_IsOnTheBoard()
    {
        var lines = await LinesAsync();

        var onTheBoard = lines.Where(line => line.CoinCode is not null).Select(line => line.CoinCode!).ToHashSet();

        Assert.Equal(
            EveryMintage.Where(code => code is not (GoldCoinCatalog.Resat or GoldCoinCatalog.Hamit)).ToHashSet(),
            onTheBoard
        );
    }

    /// <summary>The counter still trades what a board leaves off: only the board has no line.</summary>
    [Fact]
    public async Task TheCounterKeepsEveryLineTheBoardLeavesOff()
    {
        var counter = await new PriceBoardCatalog(Coins()).AllAsync(CancellationToken.None);

        Assert.Contains(counter, entry => entry.CoinCode == GoldCoinCatalog.Resat);
        Assert.Contains(counter, entry => entry.CoinCode == GoldCoinCatalog.Hamit);
    }

    private static async Task<HashSet<string>> KeysAsync() =>
        (await LinesAsync()).Select(line => line.AssetKey).ToHashSet(StringComparer.Ordinal);

    private static Task<IReadOnlyList<PriceScreenLine>> LinesAsync() =>
        new PriceScreenCatalog(new PriceBoardCatalog(Coins())).AllAsync(CancellationToken.None);

    private static StubGoldCoinCatalog Coins() =>
        new(
            EveryMintage
                .Select(
                    (code, index) =>
                        new GoldCoin
                        {
                            Id = index + 1,
                            Code = code,
                            DisplayOrder = index,
                            IsActive = true,
                            PureGoldGrams = 1m,
                        }
                )
                .ToDictionary(coin => coin.Id)
        );
}
