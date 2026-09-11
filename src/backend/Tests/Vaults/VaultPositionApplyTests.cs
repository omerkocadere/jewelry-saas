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
        VaultMovementType type,
        VaultSourceKind source = VaultSourceKind.Manual
    ) => new(++_nextId, DateTimeOffset.UnixEpoch.AddMinutes(_nextId), type, source, quantity, costBasis);

    private static PositionEntry In(decimal quantity, decimal? cost) =>
        Entry(quantity, cost, VaultMovementType.SaleTender);

    private static PositionEntry Out(decimal quantity) => Entry(-quantity, null, VaultMovementType.SaleItemOut);

    [Fact]
    public void ReplayIsTheFoldOfApply()
    {
        PositionEntry[] entries = [In(20m, 17.800m), In(10m, 9.500m), Out(15m), In(5m, 4.600m)];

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

        var step = VaultPositionMath.Apply(held, Out(15m));

        Assert.Equal(13.650m, step.Relieved?.PureGoldGrams);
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

        var sold = VaultPositionMath.Apply(held, Out(15m));

        var undone = VaultPositionMath.Apply(
            sold.Position,
            Entry(15m, sold.Relieved?.PureGoldGrams, VaultMovementType.Reversal)
        );

        Assert.Equal(held, undone.Position);
    }

    [Fact]
    public void ATransferMovesNothing()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var moved = VaultPositionMath.Apply(
            held,
            Entry(-20m, null, VaultMovementType.TransferOut, VaultSourceKind.VaultTransfer)
        );
        var arrived = VaultPositionMath.Apply(
            moved.Position,
            Entry(20m, 18m, VaultMovementType.TransferIn, VaultSourceKind.VaultTransfer)
        );

        // Carrying gold from the depo to the counter is not trade, either way.
        Assert.Equal(held, moved.Position);
        Assert.Equal(held, arrived.Position);
        Assert.Null(moved.Relieved?.PureGoldGrams);
    }

    [Fact]
    public void AnOutgoingMovementWithNoRate_KeepsThePositionWhole()
    {
        // A count shortage written during a feed outage. What left is unknown in money; what it was
        // held at is not, because the average is already in has. The position stays trustworthy — the
        // alternative left every future sale of this valuable uncosted.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var step = VaultPositionMath.Apply(held, Out(5m));

        Assert.Equal(4.450m, step.Relieved?.PureGoldGrams);
        Assert.Equal(0, step.Position.UnsealedMovementCount);
        Assert.Equal(0.89m, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AnIncomingMovementWithNoSeal_MarksThePositionIncomplete()
    {
        // The other direction has no such answer: metal arrived and nothing recorded what it cost.
        var step = VaultPositionMath.Apply(VaultPosition.Empty, In(10m, cost: null));

        Assert.Equal(1, step.Position.UnsealedMovementCount);
        Assert.Null(step.Relieved?.PureGoldGrams);
        Assert.Null(VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 10m));
    }

    /// <summary>
    /// <b>Leaving an incomplete position records what it took and claims no profit on it.</b> The
    /// average covers less than the metal, so a gain measured against it is a figure about nothing —
    /// but the position was still moved by a real number, and that number has to be written down.
    /// </summary>
    /// <remarks>
    /// <para>This is the one that got out. <c>CarryingUnitCost</c> has always refused an incomplete
    /// position, so a fiş measuring a payout against it booked no drawer profit — but this branch
    /// never asked, and stamped the movement with a share of the same broken average anyway.
    /// ₺30.000 counted out of such a drawer read <c>+0,405 Has</c> on the ledger row and
    /// <c>0,000</c> on the fiş that produced it: two answers to one question, and the second kâr a
    /// jeweler could not reconcile with the day's.</para>
    ///
    /// <para><b>The first fix withheld both figures, and that broke the other end.</b> With no basis
    /// on the row a reversal had nothing to put back, so cancelling such a fiş left the shop's cost
    /// permanently light by whatever the departure had taken. The withholding belongs to the claim
    /// alone — see <see cref="ReversingADepartureFromAnIncompletePosition_PutsBackWhatItTook"/>.</para>
    /// </remarks>
    [Fact]
    public void LeavingAnIncompletePosition_ReportsItsCostButNoProfit()
    {
        var poisoned = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, cost: null)]);

        var step = VaultPositionMath.Apply(poisoned, Out(5m));

        // 17,800 over 30 held is 0,59333… a gram; five leave with 2,967 of it, and the position went
        // down by exactly that.
        Assert.Equal(2.967m, step.Relieved?.PureGoldGrams);
        Assert.Equal(17.800m - 2.967m, step.Position.PureGoldCost);

        // What is refused is the claim, and it is refused the same way the fiş refuses it — that
        // agreement is the whole point, and reading both here is what would fail if either side
        // moved alone.
        Assert.False(step.Relieved!.Value.CoversEverythingHeld);
        Assert.Null(VaultPositionMath.CarryingUnitCost(poisoned, ledgerQuantity: 30m));
    }

    /// <summary>
    /// ⭐ Cancelling a fiş that sold out of an incomplete position puts back exactly what it took.
    /// </summary>
    /// <remarks>
    /// The movement carries its relieved figure whether or not a profit could be claimed on it, so
    /// <c>MovementBasis.CarriedFrom</c> has something to carry and the position lands where it stood.
    /// Withheld, the reversal carried a null the seal then filled in with the line's market value —
    /// so a voided fiş moved the shop's basis by the difference between what the metal fetched and
    /// what it had cost, once per cancellation, with nothing on any screen to show it.
    /// </remarks>
    [Fact]
    public void ReversingADepartureFromAnIncompletePosition_PutsBackWhatItTook()
    {
        var poisoned = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, cost: null)]);

        var sold = VaultPositionMath.Apply(poisoned, Out(5m));

        var undone = VaultPositionMath.Apply(
            sold.Position,
            Entry(5m, sold.Relieved?.PureGoldGrams, VaultMovementType.Reversal)
        );

        Assert.Equal(poisoned, undone.Position);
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

        var step = VaultPositionMath.Apply(poisoned, Out(6m));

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

        var undone = VaultPositionMath.Apply(arrived.Position, Entry(-10m, 9.500m, VaultMovementType.Reversal));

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

        var undone = VaultPositionMath.Apply(blind.Position, Entry(-10m, null, VaultMovementType.Reversal));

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
            Entry(-20m, null, VaultMovementType.TransferOut, VaultSourceKind.VaultTransfer)
        );

        var refused = VaultPositionMath.Apply(
            sent.Position,
            Entry(20m, 18m, VaultMovementType.Reversal, VaultSourceKind.VaultTransfer)
        );

        Assert.Equal(held, sent.Position);
        Assert.Equal(held, refused.Position);
    }
}
