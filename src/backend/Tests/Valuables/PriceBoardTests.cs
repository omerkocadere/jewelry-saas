using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Valuables.GetPriceBoard;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins the counter's price board: every valuable a tile can show, priced through the same door the
/// single quote uses, one unit each.
/// </summary>
/// <remarks>
/// The board is what lets a tap add a line at once — the price is already on the tile. A valuable
/// missing from it is a tile that can only ever open the fallback dialog, so the list itself is the
/// contract, not just the prices.
/// </remarks>
public class PriceBoardTests
{
    private static readonly GoldCoin Ceyrek = new()
    {
        Id = 3,
        Code = GoldCoinCatalog.CeyrekYeni,
        GramWeight = 1.754m,
        Fineness = 0.916m,
        PureGoldGrams = 1.605m,
        IsActive = true,
    };

    private static readonly GoldCoin RetiredCoin = new()
    {
        Id = 9,
        Code = "RETIRED",
        GramWeight = 7m,
        Fineness = 0.916m,
        PureGoldGrams = 6.4m,
        IsActive = false,
    };

    private static StubGoldCoinCatalog Catalog =>
        new(new Dictionary<int, GoldCoin> { [Ceyrek.Id] = Ceyrek, [RetiredCoin.Id] = RetiredCoin });

    [Fact]
    public async Task Board_ListsEveryValuableTheCounterCanShow_OnceEach()
    {
        var valuation = new RecordingValuation();
        var handler = new GetPriceBoardQueryHandler(valuation, new PriceBoardCatalog(Catalog));

        var result = await handler.Handle(new GetPriceBoardQuery(ValuationSide.Sell, DisplayCurrency.TRY), default);

        Assert.True(result.IsSuccess);

        var keys = result.Value.Select(row => row.Valuable.AssetKey).ToList();

        var expected = new[]
            {
                ValuableRef.Cash(SettlementUnit.TRY),
                ValuableRef.Cash(SettlementUnit.USD),
                ValuableRef.Cash(SettlementUnit.EUR),
                ValuableRef.Coin(Ceyrek.Id),
            }
            .Concat(KaratFineness.GoldBarKarats.Select(ValuableRef.GoldBar))
            .Concat(KaratFineness.GoldKarats.Select(ValuableRef.ScrapGold))
            .Concat(KaratFineness.SilverBarKarats.Select(ValuableRef.SilverBar))
            .Select(asset => asset.AssetKey);

        Assert.Equal(expected.Order(), keys.Order());
    }

    [Fact]
    public async Task Board_LeavesOutARetiredCoin()
    {
        // A switched-off coin must still name an old drawer row, but a tile for it would book a new
        // one against a price nobody quotes.
        var handler = new GetPriceBoardQueryHandler(new RecordingValuation(), new PriceBoardCatalog(Catalog));

        var result = await handler.Handle(new GetPriceBoardQuery(ValuationSide.Sell, DisplayCurrency.TRY), default);

        Assert.DoesNotContain(result.Value, row => row.Valuable.GoldCoinId == RetiredCoin.Id);
    }

    [Fact]
    public async Task Board_PricesOneUnit_OnTheAskedSideAndCurrency()
    {
        var valuation = new RecordingValuation();
        var handler = new GetPriceBoardQueryHandler(valuation, new PriceBoardCatalog(Catalog));

        await handler.Handle(new GetPriceBoardQuery(ValuationSide.Buy, DisplayCurrency.USD), default);

        Assert.NotEmpty(valuation.Calls);
        Assert.All(
            valuation.Calls,
            call =>
            {
                Assert.Equal(1m, call.Quantity);
                Assert.Equal(ValuationSide.Buy, call.Side);
                Assert.Equal(DisplayCurrency.USD, call.Currency);
            }
        );
    }

    [Fact]
    public async Task Board_CarriesTheQuote_AndLeavesAnUnquotedValuableEmpty()
    {
        // Unquoted is a row with no price, never a zero: a zero on a tile is a çeyrek handed over for
        // nothing by the next tap.
        var valuation = new RecordingValuation
        {
            Answer = asset =>
                asset.Kind == ValuableKind.GoldCoin
                    ? new ValuationResult(11_250m, 11_250m, 1.605m, 7_000m)
                    : ValuationResult.Unquoted(),
        };
        var handler = new GetPriceBoardQueryHandler(valuation, new PriceBoardCatalog(Catalog));

        var result = await handler.Handle(new GetPriceBoardQuery(ValuationSide.Sell, DisplayCurrency.TRY), default);

        var coin = Assert.Single(result.Value, row => row.Valuable.Kind == ValuableKind.GoldCoin);
        Assert.Equal(11_250m, coin.UnitPrice);

        Assert.All(
            result.Value.Where(row => row.Valuable.Kind != ValuableKind.GoldCoin),
            row => Assert.Null(row.UnitPrice)
        );
    }

    private sealed record Call(ValuableRef Asset, decimal Quantity, ValuationSide Side, DisplayCurrency Currency);

    private sealed class RecordingValuation : IValuationService
    {
        public List<Call> Calls { get; } = [];

        public Func<ValuableRef, ValuationResult> Answer { get; init; } = _ => ValuationResult.Unquoted();

        public Task<Result<ValuationResult>> ValueAsync(
            ValuableRef asset,
            decimal quantity,
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls.Add(new Call(asset, quantity, side, currency));
            return Task.FromResult(Result.Success(Answer(asset)));
        }

        // The counter's tiles are valuables; the has line is a price screen's alone.
        public Task<decimal?> QuotePureGoldAsync(
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException("The counter's board never quotes the has line.");
    }
}
