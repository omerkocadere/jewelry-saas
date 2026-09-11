using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A cancelled fiş puts back the number it took, and nothing near it.
/// </summary>
/// <remarks>
/// <para><c>MovementBasis.CarriedFrom</c> copies the original's seal so a reversal moves the position
/// by the exact negative of what the original moved it by. It was copied into <c>Stamp</c>, which
/// falls back to what the line was <i>worth</i> whenever a basis is absent — right for a figure being
/// worked out now, and wrong for one being copied. A departure the drawer could report no cost for
/// carried a null, the fallback turned it into the line's market value, and voiding the fiş handed
/// the shop back a different figure than it had given up.</para>
///
/// <para>Two changes close it and both are load-bearing: the basis is now always recorded on a
/// departure (<c>VaultMovement.Relieve</c>), so there is something to carry, and a carried seal goes
/// through <c>VaultMovement.Restamp</c>, which copies nulls as nulls.</para>
/// </remarks>
public class CarriedSealTests
{
    private const int VaultId = 7;
    private const decimal Rate = 7_000m;

    private static readonly VaultMovementContext Bare = new(
        DateTimeOffset.UnixEpoch,
        ActorId: 1,
        ActorFullName: "Test Seller"
    );

    private static VaultMovement Payout(decimal amount) =>
        VaultMovement.Create(VaultId, ValuableRef.Cash(SettlementUnit.TRY), amount, VaultMovementType.Withdrawal, Bare);

    /// <summary>The leg that puts a withdrawal back. A reversal has no direction of its own.</summary>
    private static VaultMovement Undo(decimal amount) =>
        VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            amount,
            VaultMovementType.Reversal,
            Bare,
            VaultDirection.In
        );

    private static MovementSeal Market => new(Rate, CostBasisPureGold: null, RateSource: PureGoldRateSource.Feed);

    [Fact]
    public void ADepartureRecordsWhatItTook_EvenWhereNoProfitCanBeClaimed()
    {
        var payout = Payout(30_000m);
        payout.Stamp(Market);

        // The drawer's average does not cover everything it holds, so the gain is a figure about
        // nothing — but 4,000 has genuinely left the position and the row has to say so.
        payout.Relieve(new RelievedCost(4.000m, CoversEverythingHeld: false));

        Assert.Equal(4.000m, payout.CostBasisPureGold);
        Assert.Null(payout.RealizedProfitPureGold);
    }

    [Fact]
    public void ASoundAverageStillBooksTheProfit()
    {
        var payout = Payout(30_000m);
        payout.Stamp(Market);
        payout.Relieve(new RelievedCost(4.000m, CoversEverythingHeld: true));

        // ₺30.000 at 7.000 fetches 4,286 has against 4,000 given up.
        Assert.Equal(4.286m, payout.PureGoldValue);
        Assert.Equal(0.286m, payout.RealizedProfitPureGold);
    }

    /// <summary>
    /// ⭐ The one that got out: a reversal must not invent a basis the original did not have.
    /// </summary>
    [Fact]
    public void ACarriedNullBasis_StaysNull()
    {
        var original = Payout(30_000m);
        original.Stamp(Market);
        original.Relieve(relieved: null);

        Assert.Null(original.CostBasisPureGold);

        var reversal = Undo(30_000m);

        reversal.Restamp(MovementBasis.CarriedFrom(original).Carried!.Value);

        // Stamped — the rate is real and so is what the line was worth — and carrying no cost, which
        // is what the original carried. Through Stamp this read 4,286: the market value of the line,
        // added straight back into a position that had never been reduced by it.
        Assert.Equal(Rate, reversal.PureGoldRate);
        Assert.Equal(4.286m, reversal.PureGoldValue);
        Assert.Null(reversal.CostBasisPureGold);
        Assert.Null(reversal.RealizedProfitPureGold);
    }

    [Fact]
    public void ACarriedProfit_IsBookedAsItsExactNegative()
    {
        var original = Payout(30_000m);
        original.Stamp(Market);
        original.Relieve(new RelievedCost(4.000m, CoversEverythingHeld: true));

        var reversal = Undo(30_000m);

        reversal.Restamp(MovementBasis.CarriedFrom(original).Carried!.Value);

        Assert.Equal(4.000m, reversal.CostBasisPureGold);
        Assert.Equal(-0.286m, reversal.RealizedProfitPureGold);
    }

    /// <summary>
    /// An unstamped original leaves an unstamped reversal, so a legacy fiş can still be cancelled.
    /// </summary>
    [Fact]
    public void AnUnstampedOriginal_LeavesTheReversalUnstamped()
    {
        var original = Payout(30_000m);

        var reversal = Undo(30_000m);

        reversal.Restamp(MovementBasis.CarriedFrom(original).Carried!.Value);

        Assert.Null(reversal.PureGoldRate);
        Assert.Null(reversal.PureGoldValue);
        Assert.Null(reversal.CostBasisPureGold);
    }
}
