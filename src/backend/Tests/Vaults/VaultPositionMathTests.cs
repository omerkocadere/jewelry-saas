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
    private static PositionEntry In(
        decimal quantity,
        decimal? cost,
        VaultMovementType type = VaultMovementType.SaleTender
    ) => new(++_nextId, DateTimeOffset.UnixEpoch.AddMinutes(_nextId), type, SourceOf(type), quantity, cost);

    /// <summary>Metal leaving, and what it fetched.</summary>
    private static PositionEntry Out(decimal quantity, VaultMovementType type = VaultMovementType.SaleItemOut) =>
        new(++_nextId, DateTimeOffset.UnixEpoch.AddMinutes(_nextId), type, SourceOf(type), -quantity, null);

    /// <summary>
    /// Where a leg of this kind comes from. <c>VaultTransferPosting</c> is the only writer of the two
    /// transfer types and always stamps the transfer as their source, so a fixture that said
    /// otherwise would be testing a shape the app cannot produce.
    /// </summary>
    private static VaultSourceKind SourceOf(VaultMovementType type) =>
        type is VaultMovementType.TransferIn or VaultMovementType.TransferOut
            ? VaultSourceKind.VaultTransfer
            : VaultSourceKind.Manual;

    [Fact]
    public void TwoPurchasesAtDifferentRates_AverageIsWeightedByQuantity()
    {
        // 20 g at 6.800 and 10 g at 7.400, both expressed in has at the rate of their own day:
        // 136.000 ₺ and 74.000 ₺ against a 7.000 ₺ gram is 19,429 and 10,571 has.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 19.429m), In(10m, 10.571m)]);

        Assert.Equal(30m, position.Quantity);
        Assert.Equal(30m, position.PureGoldCost);
        Assert.Equal(1m, position.UnitCostPureGold);
    }

    [Fact]
    public void ASale_RelievesAtTheAverageAndLeavesItUnchanged()
    {
        // 30 g held at 1,000 has a gram. Half of it leaves and fetches 1,100 a gram.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 20m), In(10m, 10m)]);

        var step = VaultPositionMath.Apply(held, Out(15m));

        Assert.Equal(15m, step.Position.Quantity);
        Assert.Equal(15m, step.Position.PureGoldCost);

        // Selling half the gold does not change what the other half cost.
        Assert.Equal(1m, step.Position.UnitCostPureGold);

        // 15 g left at the average, so 15,000 has went with them and the movement earned the
        // 1,500 above it. The gain is the movement's — see VaultMovement.RealizedProfitPureGold.
        Assert.Equal(15m, step.Relieved?.PureGoldGrams);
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
            Out(4m, VaultMovementType.TransferOut),
            In(4m, 9_999m, VaultMovementType.TransferIn),
        };

        var position = VaultPositionMath.Replay(VaultPosition.Empty, entries);

        Assert.Equal(10m, position.Quantity);
        Assert.Equal(10m, position.PureGoldCost);
    }

    [Fact]
    public void MetalWalkingBetweenTwoCounters_IsStillTheShopsAndStillCosted()
    {
        // The replay skips both transfer legs, so the position still counts metal that has left its
        // drawer. The drawers do not — it is in nobody's balances until the far end accepts it. Ask
        // CarryingUnitCost with the drawers alone and the two disagree, so it refuses: while any
        // transfer was pending, every fiş line of that valuable booked no profit and a count sheet
        // with a surplus could not be closed. VaultLedgerReads.HeldAsync is what adds the envelope
        // back, and it is now the one read both the reader and the writer go through.
        var position = VaultPositionMath.Replay(
            VaultPosition.Empty,
            [In(10m, 10m), Out(4m, VaultMovementType.TransferOut)]
        );

        Assert.Equal(10m, position.Quantity);

        // Six in the drawers, four in the envelope.
        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 6m));
        Assert.Equal(1m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 10m));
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

        // The metal leaves at its full fine content once refined, and what it earned is what it
        // fetched less what the drawer was relieved of.
        var refined = VaultPositionMath.Apply(position, Out(1.521m));
        var earned = 1.521m - refined.Relieved!.Value.PureGoldGrams;

        // Rounded at three decimals, which is where every has figure in the module is read and
        // stored. The arithmetic itself rounds nothing — 1,482 ÷ 1,521 does not terminate, so
        // relieving the whole holding leaves a residue around 1e-28. Rounding each step to hide it
        // is what actually loses grams; rounding once at the edge does not.
        Assert.Equal(0.039m, decimal.Round(earned, 3));
        Assert.Equal(0.092m, decimal.Round(0.053m + earned, 3));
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
    public void AnAnchor_IsWhereTheReplayStarts()
    {
        // A period close: 47,300 g declared at 6.500 a gram, then an ordinary purchase after it.
        var opening = new VaultPosition(Quantity: 47.300m, PureGoldCost: 43.907m, UnsealedMovementCount: 0);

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
        var sale = Out(6m);

        var ordered = VaultPositionMath.Replay(VaultPosition.Empty, [purchase, second, sale]);
        var shuffled = VaultPositionMath.Replay(VaultPosition.Empty, [sale, second, purchase]);

        Assert.Equal(ordered.Quantity, shuffled.Quantity);
        Assert.Equal(ordered.PureGoldCost, shuffled.PureGoldCost);
    }

    [Fact]
    public void AnEmptiedDrawer_HoldsNoCostAndNoAverage()
    {
        // Everything bought at 1,000 leaves at 1,200: the whole cost goes with it, and the 2,000
        // it earned is stamped on the movement rather than left behind here.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(10m, 10m), Out(10m)]);

        Assert.Equal(0m, position.Quantity);
        Assert.Equal(0m, position.PureGoldCost);
        Assert.Equal(0m, position.UnitCostPureGold);
    }

    /// <summary>
    /// Cycling the drawer's own money through the drawer cannot manufacture profit: every round trip
    /// that will ever be made, added together, comes to exactly the gain that was already standing
    /// there before anyone touched it.
    /// </summary>
    /// <remarks>
    /// <para><b>The question a jeweler asks the first time a cash row books a gain.</b> ₺1.000 leaves
    /// the drawer, ₺1.000 comes straight back, and the outgoing leg earns. If that were earning, the
    /// counter could run the pair all afternoon and print money — so either the model is wrong or the
    /// gain was not created by the pair.</para>
    ///
    /// <para><b>It was not.</b> The leg going out is relieved at the average; the leg coming back is
    /// sealed at <i>today's</i> rate, which lifts the average by precisely what the pair just booked.
    /// Realised and unrealised are one pot with a line through it, and a round trip only moves the
    /// line. The second pair therefore earns less than the first, and the hundredth earns almost
    /// nothing.</para>
    ///
    /// <para>Guarding it here rather than at the fiş, because the bound is a property of
    /// <see cref="VaultPositionMath.Apply"/> alone: no validation rule, no screen and no document type
    /// is holding this door shut, and any of them could be relaxed without opening it.</para>
    /// </remarks>
    [Fact]
    public void CyclingTheDrawersOwnMoney_OnlyEverRealisesTheGainThatAlreadyStood()
    {
        // ₺5.000 taken in when has was 8.000 ₺, so the drawer holds them at 0,625 has. Gold has since
        // fallen to 6.250 ₺, which is the whole reason the same money is worth 0,800 has today.
        const decimal held = 5_000m;
        const decimal worthToday = 0.800m;
        var drawer = VaultPositionMath.Replay(VaultPosition.Empty, [In(held, 0.625m)]);

        // Everything this money could ever realise, standing there before a single movement.
        var standing = worthToday - drawer.PureGoldCost;
        Assert.Equal(0.175m, standing);

        // ₺1.000 out and ₺1.000 straight back in, fifteen times over.
        const decimal leg = 1_000m;
        var fetches = worthToday * leg / held; // 0,160 has a leg, at today's rate
        var earned = new List<decimal>();

        for (var trip = 0; trip < 15; trip++)
        {
            var payout = VaultPositionMath.Apply(drawer, Out(leg));
            earned.Add(fetches - payout.Relieved!.Value.PureGoldGrams);
            drawer = VaultPositionMath.Apply(payout.Position, In(leg, fetches)).Position;
        }

        // The first pair books what the screen shows, and no pair after it books more. Not strictly
        // less all the way down: what a departure relieves is rounded to the module's three decimals
        // — it is stamped on the movement and a reversal reads it back — so once the trips are into
        // the third decimal two neighbours can land on the same figure. The direction is the claim,
        // and it never reverses.
        Assert.Equal(0.035m, earned[0]);
        Assert.Equal(0.028m, earned[1]);
        Assert.True(earned.Zip(earned.Skip(1)).All(pair => pair.Second <= pair.First));

        // Fifteen round trips and not a milligram more than was there to begin with — nor would
        // fifteen thousand, because each one can only take a share of what the last one left.
        Assert.True(earned.Sum() < standing);

        // Where the rest went: nowhere. What was realised plus what is still unrealised is what
        // stood at the start, exactly. Still an equality with the rounding above, and that is not a
        // coincidence: the position is moved by the very figure the movement reports, so whatever
        // rounding does to one it does to the other and the two sides cannot come apart.
        Assert.Equal(standing, earned.Sum() + (worthToday - drawer.PureGoldCost));

        // And the money itself never moved: the drawer holds what it always held.
        Assert.Equal(held, drawer.Quantity);
    }
}
