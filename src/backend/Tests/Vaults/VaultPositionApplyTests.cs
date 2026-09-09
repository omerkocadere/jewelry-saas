using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// One movement applied to a position — the step both the live drawer and the replay take.
/// </summary>
/// <remarks>
/// <b>The guarantee this file exists for is <see cref="ReplayIsTheFoldOfApply"/>.</b> The drawer
/// maintains its position as each movement is written; the replay rebuilds it from the ledger. If
/// those were two implementations of one rule they would eventually disagree, and the disagreement
/// would be a cost basis nobody could explain. They are one function and its fold.
/// </remarks>
public class VaultPositionApplyTests
{
    private static int _nextId;

    private static PositionEntry Entry(
        decimal quantity,
        decimal? costBasis,
        decimal? value,
        VaultMovementType type,
        VaultSourceKind source = VaultSourceKind.Manual
    ) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            type,
            source,
            null,
            quantity,
            costBasis,
            value
        );

    private static PositionEntry In(decimal quantity, decimal? cost) =>
        Entry(quantity, cost, cost, VaultMovementType.SaleTender);

    private static PositionEntry Out(decimal quantity, decimal? fetched) =>
        Entry(-quantity, null, fetched, VaultMovementType.SaleItemOut);

    [Fact]
    public void ReplayIsTheFoldOfApply()
    {
        PositionEntry[] entries = [In(20m, 17.800m), In(10m, 9.500m), Out(15m, 16m), In(5m, 4.600m)];

        var folded = entries.Aggregate(
            VaultPosition.Empty,
            (position, entry) => VaultPositionMath.Apply(position, entry).Position
        );

        Assert.Equal(VaultPositionMath.Replay(VaultPosition.Empty, entries), folded);
    }

    [Fact]
    public void AnOutgoingMovementRelievesAtTheAverageAndReportsIt()
    {
        // 30 g held at 0,910. Fifteen leave, so 13,650 has leaves with them — and the drawer must be
        // told the figure, because the movement stamps it and a reversal puts it back.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        var step = VaultPositionMath.Apply(held, Out(15m, 16m));

        Assert.Equal(13.650m, step.RelievedPureGold);
        Assert.Equal(15m, step.Position.Quantity);
        Assert.Equal(13.650m, step.Position.PureGoldCost);

        // Selling half the gold does not change what the other half cost.
        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AReversalPutsBackExactlyWhatWasRelieved()
    {
        // The reason CancelledSources could be deleted. The reversal carries the original's relieved
        // cost, so quantity and cost land exactly where they were and the average never drifts.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        var sold = VaultPositionMath.Apply(held, Out(15m, 16m));

        var undone = VaultPositionMath.Apply(
            sold.Position,
            Entry(15m, sold.RelievedPureGold, 16m, VaultMovementType.Reversal)
        );

        Assert.Equal(held, undone.Position);
    }

    [Fact]
    public void ATransferMovesNothing()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var moved = VaultPositionMath.Apply(
            held,
            Entry(-20m, null, 18m, VaultMovementType.TransferOut, VaultSourceKind.VaultTransfer)
        );
        var arrived = VaultPositionMath.Apply(
            moved.Position,
            Entry(20m, 18m, 18m, VaultMovementType.TransferIn, VaultSourceKind.VaultTransfer)
        );

        // Carrying gold from the depo to the counter is not trade, either way.
        Assert.Equal(held, moved.Position);
        Assert.Equal(held, arrived.Position);
        Assert.Null(moved.RelievedPureGold);
    }

    [Fact]
    public void AnOutgoingMovementWithNoRate_KeepsThePositionWhole()
    {
        // A count shortage written during a feed outage. What left is unknown in money; what it was
        // held at is not, because the average is already in has. The position stays trustworthy — the
        // alternative left every future sale of this valuable uncosted.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var step = VaultPositionMath.Apply(held, Out(5m, fetched: null));

        Assert.Equal(4.450m, step.RelievedPureGold);
        Assert.Equal(0, step.Position.UnsealedMovementCount);
        Assert.Equal(0.89m, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AnIncomingMovementWithNoSeal_MarksThePositionIncomplete()
    {
        // The other direction has no such answer: metal arrived and nothing recorded what it cost.
        var step = VaultPositionMath.Apply(VaultPosition.Empty, In(10m, cost: null));

        Assert.Equal(1, step.Position.UnsealedMovementCount);
        Assert.Null(step.RelievedPureGold);
        Assert.Null(VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 10m));
    }

    /// <summary>
    /// <b>Leaving an incomplete position relieves nothing it can report.</b> The average covers less
    /// than the metal, so a share of it is a figure about nothing.
    /// </summary>
    /// <remarks>
    /// This is the one that got out. <c>CarryingUnitCost</c> has always refused an incomplete
    /// position, so a fiş measuring a payout against it booked no drawer profit — but this branch
    /// never asked, and stamped the movement with a share of the same broken average anyway.
    /// ₺30.000 counted out of such a drawer read <c>+0,405 Has</c> on the ledger row and
    /// <c>0,000</c> on the fiş that produced it: two answers to one question, and the second kâr a
    /// jeweler could not reconcile with the day's.
    /// </remarks>
    [Fact]
    public void LeavingAnIncompletePosition_ReportsNoCostAndSoNoProfit()
    {
        var poisoned = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, cost: null)]);

        var step = VaultPositionMath.Apply(poisoned, Out(5m, fetched: 4.600m));

        Assert.Null(step.RelievedPureGold);

        // The same refusal the fiş already made, from the same position — that agreement is the
        // whole point, and reading both here is what would fail if either side moved alone.
        Assert.Null(VaultPositionMath.CarryingUnitCost(poisoned, ledgerQuantity: 30m));
    }

    /// <summary>
    /// The average is still relieved even while it is withheld, so it does not climb as the drawer
    /// drains. An average that rises while metal leaves is worse than one that is understated: the
    /// first invents profit for whatever is left, the second only declines to answer.
    /// </summary>
    [Fact]
    public void AnIncompletePositionStillRelieves_SoItsAverageDoesNotClimb()
    {
        var poisoned = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, cost: null)]);
        var before = poisoned.UnitCostPureGold;

        var step = VaultPositionMath.Apply(poisoned, Out(6m, fetched: 5.400m));

        Assert.Equal(24m, step.Position.Quantity);
        Assert.Equal(before, step.Position.UnitCostPureGold);

        // And it stays incomplete: a departure answers nothing about the arrival that broke it.
        Assert.Equal(1, step.Position.UnsealedMovementCount);
    }

    /// <summary>
    /// ⭐ The other half of <see cref="AReversalPutsBackExactlyWhatWasRelieved"/>, and the one that was
    /// missing: undoing something that <b>arrived</b>.
    /// </summary>
    /// <remarks>
    /// A cancelled cash sale is exactly this. The reversal carries the seal the tender came in under,
    /// and has to take back that figure — not what the drawer happens to average today. Relieved at
    /// the average instead, the quantity lands exactly and the cost does not, so a shop's cost basis
    /// drifts once per voided fiş with nothing on any screen to show it. Measured at ₺1.000: 0,010
    /// has, about ₺70, in whichever direction the rate had moved.
    /// </remarks>
    [Fact]
    public void ReversingAnArrival_TakesBackExactlyWhatItBrought()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        // Taken in at 0,950 a gram, into a drawer averaging 0,890.
        var arrived = VaultPositionMath.Apply(held, In(10m, 9.500m));

        var undone = VaultPositionMath.Apply(
            arrived.Position,
            Entry(-10m, 9.500m, 9.500m, VaultMovementType.Reversal)
        );

        Assert.Equal(held, undone.Position);
    }

    /// <summary>
    /// Undoing an arrival that never had a seal makes the position whole again.
    /// </summary>
    /// <remarks>
    /// A fiş rung up during a feed outage and then cancelled. The arrival left the position unable to
    /// answer what the drawer holds anything at; taking it back removes the reason. Left counted, the
    /// drawer stays incomplete forever and <see cref="VaultPositionMath.CarryingUnitCost"/> refuses
    /// every later sale of that valuable — a permanent consequence of a movement that no longer
    /// exists.
    /// </remarks>
    [Fact]
    public void ReversingAnUnsealedArrival_MakesThePositionWholeAgain()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var blind = VaultPositionMath.Apply(held, In(10m, cost: null));
        Assert.Equal(1, blind.Position.UnsealedMovementCount);

        var undone = VaultPositionMath.Apply(
            blind.Position,
            Entry(-10m, null, null, VaultMovementType.Reversal)
        );

        Assert.Equal(held, undone.Position);
        Assert.Equal(0.89m, VaultPositionMath.CarryingUnitCost(undone.Position, ledgerQuantity: 20m));
    }

    /// <summary>
    /// ⭐ A transfer that was refused leaves the position exactly where it stood.
    /// </summary>
    /// <remarks>
    /// <para><b>All three legs, not two.</b> The value goes out of the source, and either lands in the
    /// target or comes back — and none of the three is trade, because the shop owns the same things
    /// throughout. The return leg is written as a <see cref="VaultMovementType.Reversal"/> rather than
    /// a <see cref="VaultMovementType.TransferIn"/> on purpose, so the day's incoming total does not
    /// credit a drawer with receiving what it sent; that spelling is right for the ledger and used to
    /// make this the one leg the position did not skip.</para>
    ///
    /// <para>Skipped on where it came from rather than on two of the ten type values: what makes a
    /// transfer position-neutral is that it is a transfer.</para>
    /// </remarks>
    [Fact]
    public void ARefusedTransfer_LeavesThePositionWhereItWas()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var sent = VaultPositionMath.Apply(
            held,
            Entry(-20m, null, 18m, VaultMovementType.TransferOut, VaultSourceKind.VaultTransfer)
        );

        var refused = VaultPositionMath.Apply(
            sent.Position,
            Entry(20m, 18m, 18m, VaultMovementType.Reversal, VaultSourceKind.VaultTransfer)
        );

        Assert.Equal(held, sent.Position);
        Assert.Equal(held, refused.Position);
    }
}
