using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>A count is not a trade.</b> It changes how many there are, never what one cost.
/// </summary>
/// <remarks>
/// <para>Both halves were broken and in opposite directions. A <b>surplus</b> reached the drawer with
/// no value at all, so it could not be sealed — and one unsealed arrival makes <c>CarryingUnitCost</c>
/// refuse for that valuable forever, which costs the shop every profit figure it would ever quote on
/// it. A <b>shortage</b> relieved its cost correctly and then booked nothing: metal missing from a
/// drawer moved no figure anywhere, so a shop could lose a gram a month and never see it.</para>
///
/// <para>Neither half needs a rate, and that is the point of doing it this way: what the drawer holds
/// a gram at is already in fine gold. A count taken while the feed is down is still a count.</para>
/// </remarks>
public class CountAdjustmentTests
{
    private const int VaultId = 7;

    /// <summary>20 g of 22K at the shop's own 0,890 — the drawer every case below starts from.</summary>
    private static readonly VaultPosition Held = new(Quantity: 20m, PureGoldCost: 17.800m, UnsealedMovementCount: 0);

    private const decimal Average = 0.890m;

    private static readonly VaultMovementContext Bare = new(
        DateTimeOffset.UnixEpoch,
        ActorId: 1,
        ActorFullName: "Test Seller"
    );

    private static VaultMovement Adjustment(decimal quantity, VaultDirection direction) =>
        VaultMovement.Create(
            VaultId,
            ValuableRef.ScrapGold(Karat.Karat22),
            quantity,
            VaultMovementType.CountAdjustment,
            Bare,
            direction
        );

    private static PositionEntry EntryFor(VaultMovement movement) =>
        new(
            1,
            movement.OccurredAt,
            movement.MovementType,
            VaultSourceKind.VaultCount,
            null,
            movement.Quantity,
            movement.CostBasisPureGold,
            movement.PureGoldValue
        );

    [Fact]
    public void ASurplusIsCarriedAtWhatTheDrawerAlreadyHoldsIt()
    {
        var found = Adjustment(2m, VaultDirection.In);

        found.Adjust(Average * 2m);

        Assert.Equal(1.780m, found.CostBasisPureGold);
    }

    /// <summary>
    /// The whole reason a surplus enters at the average rather than at nothing: the average must not
    /// move. Entering it free would book found metal as profit the moment it left — and let a shop
    /// manufacture a good month by recording badly.
    /// </summary>
    [Fact]
    public void ASurplusLeavesTheAverageExactlyWhereItWas()
    {
        var found = Adjustment(2m, VaultDirection.In);
        found.Adjust(Average * 2m);

        var step = VaultPositionMath.Apply(Held, EntryFor(found));

        Assert.Equal(22m, step.Position.Quantity);
        Assert.Equal(19.580m, step.Position.PureGoldCost);
        Assert.Equal(Average, step.Position.UnitCostPureGold);
    }

    /// <summary>
    /// And it is sealed, which is the half that was missing. An unpriced surplus used to mark the
    /// position incomplete and silence every later payout of that valuable.
    /// </summary>
    [Fact]
    public void ASurplusLeavesThePositionAnswerable()
    {
        var found = Adjustment(2m, VaultDirection.In);
        found.Adjust(Average * 2m);

        var step = VaultPositionMath.Apply(Held, EntryFor(found));

        Assert.Equal(0, step.Position.UnsealedMovementCount);
        Assert.Equal(Average, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 22m));
    }

    [Fact]
    public void AShortageBooksTheLossItIs()
    {
        var missing = Adjustment(2m, VaultDirection.Out);
        missing.Adjust(null);

        var step = VaultPositionMath.Apply(Held, EntryFor(missing));
        missing.Relieve(step.RelievedPureGold);

        // Gone, and it cost 1,780 has to have. Before `Adjust` said the movement fetched nothing, this
        // was null — the metal vanished and no figure anywhere moved.
        Assert.Equal(1.780m, missing.CostBasisPureGold);
        Assert.Equal(-1.780m, missing.RealizedProfitPureGold);
    }

    [Fact]
    public void AShortageLeavesTheAverageExactlyWhereItWas()
    {
        var missing = Adjustment(2m, VaultDirection.Out);
        missing.Adjust(null);

        var step = VaultPositionMath.Apply(Held, EntryFor(missing));

        Assert.Equal(18m, step.Position.Quantity);
        Assert.Equal(Average, step.Position.UnitCostPureGold);
    }

    /// <summary>
    /// Neither half asks the feed anything. This is what lets a shop count its drawer during a rate
    /// outage — the one moment a jeweler is most likely to be doing paperwork rather than selling.
    /// </summary>
    [Theory]
    [InlineData(VaultDirection.In)]
    [InlineData(VaultDirection.Out)]
    public void ACountNeedsNoRate(VaultDirection direction)
    {
        var movement = Adjustment(2m, direction);

        movement.Adjust(direction == VaultDirection.In ? Average * 2m : null);

        Assert.Null(movement.PureGoldRate);
        Assert.Equal(0m, movement.PureGoldValue);
    }

    /// <summary>
    /// A count that agrees with the book writes nothing at all — <c>VaultCount.Settle</c> returns no
    /// difference, so none of the above ever runs. Pinned because the cheapest way to break the two
    /// rules above is to start writing a zero adjustment for every counted line.
    /// </summary>
    [Fact]
    public void ADrawerThatCountsCorrectly_MovesNothing()
    {
        var step = VaultPositionMath.Apply(Held, EntryFor(Adjustment(0.0001m, VaultDirection.In)));

        Assert.Equal(Average, step.Position.UnitCostPureGold, precision: 3);
    }
}
