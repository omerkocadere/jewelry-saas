using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// What one unit of a valuable is held at — the figure a fiş measures a payout against.
/// </summary>
/// <remarks>
/// <para>The whole design rests on one property, so it is pinned first: <b>metal leaving does not
/// move the average.</b> That is what lets a fiş cost every outgoing line against the average that
/// stood when it opened, without caring what order its lines are in.</para>
///
/// <para>The two refusals matter as much as the answers. A holding the replay cannot account for in
/// full has no average worth quoting — a cost covering part of the metal divided by all of it is not
/// a rough figure, it is a figure about nothing — and null must never arrive as zero, which would
/// report the metal as acquired for free and turn its whole value into profit the moment it left.</para>
/// </remarks>
public class VaultCarryingValueTests
{
    private static int _nextId;

    private static PositionEntry In(decimal quantity, decimal? cost) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            VaultMovementType.SaleTender,
            VaultSourceKind.Manual,
            null,
            quantity,
            cost,
            cost
        );

    private static PositionEntry Out(decimal quantity, decimal? fetched) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            VaultMovementType.SaleItemOut,
            VaultSourceKind.Manual,
            null,
            -quantity,
            null,
            fetched
        );

    [Fact]
    public void TheAverageIsWeightedByQuantity()
    {
        // 20 g in at 0,890 a gram and 10 g in at 0,950: 17,800 + 9,500 over 30 g.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void MetalLeavingDoesNotMoveTheAverage()
    {
        // The property the whole fiş-time read depends on. 30 g held at 0,910; 15 g leaves at
        // anything at all, and the rest is still held at 0,910.
        var position = VaultPositionMath.Replay(
            VaultPosition.Empty,
            [In(20m, 17.800m), In(10m, 9.500m), Out(15m, 99m)]
        );

        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AnUnsealedMovement_LeavesNoAverageAtAll()
    {
        // A movement written during a rate outage carries no figure. The cost below it covers 20 of
        // the 30 grams held, and 17,800 ÷ 30 would quote a bargain nobody struck.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, null)]);

        Assert.Equal(1, position.UnsealedMovementCount);
        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void AReplayShortOfTheDrawer_LeavesNoAverage()
    {
        // The drawer holds 30 g; the replay accounts for 20. The missing metal predates the ledger
        // and cost something nobody recorded.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void AnEmptyDrawer_HasNothingToAverage()
    {
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), Out(20m, 18m)]);

        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 0m));
    }

    [Fact]
    public void CashIsHeldAtARatePerUnitOfItsOwnMoney()
    {
        // 50.000 ₺ in when has stood at 7.153: 6,990 has. One lira is held at 0,0001398 has, and the
        // figure is not rounded on the way out — rounding a per-unit cost to three decimals reports
        // every lira as free.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(50_000m, 6.990m)]);

        Assert.Equal(0.0001398m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 50_000m));
    }
}
