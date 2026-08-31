using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins what the shop's metal cost it, and what leaving metal earned.
/// </summary>
/// <remarks>
/// Every figure below is one a jeweler can check by hand, because that is the only way a cost basis
/// is ever trusted. The two that are not obvious — an internal transfer earning nothing, and scrap
/// entering at its book value rather than at what was paid — are the two that would silently invent
/// profit, so they get scenarios of their own.
/// </remarks>
public class VaultPositionMathTests
{
    private static int _nextId;

    /// <summary>Metal arriving, at what the drawer gave up for it.</summary>
    private static PositionEntry In(decimal quantity, decimal? cost, VaultMovementType type = VaultMovementType.SaleTender) =>
        new(++_nextId, DateTimeOffset.UnixEpoch.AddMinutes(_nextId), type, VaultSourceKind.Manual, null, quantity, cost, cost);

    /// <summary>Metal leaving, and what it fetched.</summary>
    private static PositionEntry Out(decimal quantity, decimal? fetched, VaultMovementType type = VaultMovementType.SaleItemOut) =>
        new(++_nextId, DateTimeOffset.UnixEpoch.AddMinutes(_nextId), type, VaultSourceKind.Manual, null, -quantity, null, fetched);

    /// <summary>A movement belonging to a document, so a cancellation can find its pair.</summary>
    private static PositionEntry OfDocument(int documentId, PositionEntry entry) =>
        entry with { SourceKind = VaultSourceKind.SaleDocument, SourceId = documentId };

    [Fact]
    public void TwoPurchasesAtDifferentRates_AverageIsWeightedByQuantity()
    {
        // 20 g at 6.800 and 10 g at 7.400, both expressed in has at the rate of their own day:
        // 136.000 ₺ and 74.000 ₺ against a 7.000 ₺ gram is 19,429 and 10,571 has.
        var position = VaultPositionMath.Replay(
            VaultPosition.Empty,
            [In(20m, 19.429m), In(10m, 10.571m)]
        );

        Assert.Equal(30m, position.Quantity);
        Assert.Equal(30m, position.PureGoldCost);
        Assert.Equal(1m, position.UnitCostPureGold);
        Assert.Equal(0m, position.RealizedPureGold);
    }

    [Fact]
    public void ASale_RealizesAgainstTheAverageAndLeavesItUnchanged()
    {
        // 30 g held at 1,000 has a gram. Half of it leaves and fetches 1,100 a gram.
        var position = VaultPositionMath.Replay(
            VaultPosition.Empty,
            [In(20m, 20m), In(10m, 10m), Out(15m, 16.5m)]
        );

        Assert.Equal(15m, position.Quantity);
        Assert.Equal(15m, position.PureGoldCost);

        // Selling half the gold does not change what the other half cost.
        Assert.Equal(1m, position.UnitCostPureGold);
        Assert.Equal(1.5m, position.RealizedPureGold);
    }

    [Fact]
    public void AnInternalTransfer_MovesNothingAndEarnsNothing()
    {
        // Carrying gold from the depo to the counter is not a purchase and not a sale. Held per
        // tenant precisely so this is true; per drawer, the receiving side would "buy" at today's
        // rate and the sending side "sell", booking profit on a transaction with no counterparty.
        var entries = new[]
        {
            In(10m, 10m),
            Out(4m, 9_999m, VaultMovementType.TransferOut),
            In(4m, 9_999m, VaultMovementType.TransferIn),
        };

        var position = VaultPositionMath.Replay(VaultPosition.Empty, entries);

        Assert.Equal(10m, position.Quantity);
        Assert.Equal(10m, position.PureGoldCost);
        Assert.Equal(0m, position.RealizedPureGold);
    }

    [Fact]
    public void ScrapTakenBelowItsBookValue_EntersAtTheBookValueNotAtWhatWasPaid()
    {
        // 2,60 g of 14K taken for 10.000 ₺ against a 10.374 ₺ book value, at a 7.000 ₺ gram.
        //   paid 1,429 · book 1,482 · fine gold physically inside 1,521
        // The fiş has already booked 1,482 − 1,429 = 0,053 as tender profit. Entering the drawer at
        // what was PAID would leave 1,521 − 1,429 = 0,092 still to earn, which counts that 0,053 a
        // second time. At the book value the drawer holds the 0,039 refining margin and nothing else.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(1.521m, 1.482m)]);

        Assert.Equal(1.482m, position.PureGoldCost);

        // The metal leaves at its full fine content once refined.
        var refined = VaultPositionMath.Replay(position, [Out(1.521m, 1.521m)]);

        // Rounded at three decimals, which is where every has figure in the module is read and
        // stored. The replay itself rounds nothing — 1,482 ÷ 1,521 does not terminate, so relieving
        // the whole holding leaves a residue around 1e-28. Rounding each step to hide it is what
        // actually loses grams; rounding once at the edge does not.
        Assert.Equal(0.039m, decimal.Round(refined.RealizedPureGold, 3));
        Assert.Equal(0.092m, decimal.Round(0.053m + refined.RealizedPureGold, 3));
    }

    [Fact]
    public void AnUnsealedMovement_MovesQuantityButNotCost()
    {
        // A fiş rung up during a feed outage. Treating its basis as zero would read as metal acquired
        // for nothing and turn into invented profit the moment it left, so it is counted instead and
        // every figure beside it is reported with that count.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(10m, 10m), In(5m, null)]);

        Assert.Equal(15m, position.Quantity);
        Assert.Equal(10m, position.PureGoldCost);
        Assert.Equal(1, position.UnsealedMovementCount);
    }

    [Fact]
    public void ACancelledDocument_LeavesNeitherQuantityNorProfitBehind()
    {
        // The sale relieved metal at the average of that moment; the reversal puts it back with no
        // record of what that average was. Replaying the two halves in sequence would balance the
        // drawer while the average quietly drifted — so the document is dropped whole.
        var entries = new[]
        {
            In(30m, 30m),
            OfDocument(7, Out(10m, 12m)),
            OfDocument(7, In(10m, 12m) with { MovementType = VaultMovementType.Reversal }),
        };

        var position = VaultPositionMath.Replay(VaultPosition.Empty, entries);

        Assert.Equal(30m, position.Quantity);
        Assert.Equal(30m, position.PureGoldCost);
        Assert.Equal(1m, position.UnitCostPureGold);

        // The 2,000 the cancelled sale appeared to earn is not the shop's.
        Assert.Equal(0m, position.RealizedPureGold);
    }

    [Fact]
    public void AnAnchor_IsWhereTheReplayStarts()
    {
        // A period close: 47,300 g declared at 6.500 a gram, then an ordinary purchase after it.
        var opening = new VaultPosition(Quantity: 47.300m, PureGoldCost: 43.907m, RealizedPureGold: 0m, UnsealedMovementCount: 0);

        var position = VaultPositionMath.Replay(opening, [In(2.700m, 2.500m)]);

        Assert.Equal(50m, position.Quantity);
        Assert.Equal(46.407m, position.PureGoldCost);
    }

    [Fact]
    public void OutOfOrderEntries_ProduceTheSameAverageAsOrderedOnes()
    {
        // The caller cannot get the average wrong by forgetting an OrderBy: a sale replayed before
        // the purchase that supplied it would relieve metal at an average that did not exist yet.
        var purchase = In(20m, 20m);
        var second = In(10m, 15m);
        var sale = Out(6m, 9m);

        var ordered = VaultPositionMath.Replay(VaultPosition.Empty, [purchase, second, sale]);
        var shuffled = VaultPositionMath.Replay(VaultPosition.Empty, [sale, second, purchase]);

        Assert.Equal(ordered.Quantity, shuffled.Quantity);
        Assert.Equal(ordered.PureGoldCost, shuffled.PureGoldCost);
        Assert.Equal(ordered.RealizedPureGold, shuffled.RealizedPureGold);
    }

    [Fact]
    public void AnEmptiedDrawer_HoldsNoCostAndNoAverage()
    {
        // Everything bought at 1,000 leaves at 1,200: the cost goes with it and only the gain stays.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(10m, 10m), Out(10m, 12m)]);

        Assert.Equal(0m, position.Quantity);
        Assert.Equal(0m, position.PureGoldCost);
        Assert.Equal(0m, position.UnitCostPureGold);
        Assert.Equal(2m, position.RealizedPureGold);
    }
}
