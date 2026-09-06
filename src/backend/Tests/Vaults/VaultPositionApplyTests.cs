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
        VaultMovementType type
    ) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            type,
            VaultSourceKind.Manual,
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

        var moved = VaultPositionMath.Apply(held, Entry(-20m, null, 18m, VaultMovementType.TransferOut));
        var arrived = VaultPositionMath.Apply(
            moved.Position,
            Entry(20m, 18m, 18m, VaultMovementType.TransferIn)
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
}
