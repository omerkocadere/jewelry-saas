using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// When a position row may state what it is holding, and when it must say it cannot.
/// </summary>
/// <remarks>
/// The rule earns tests of its own because both ways of getting it wrong are silent. Too strict and
/// the screen hides a figure it could prove — scrap bought on a fiş printed a dash beside a stated
/// cost. Too loose and it prints the whole holding as gain, which reads as the shop having been given
/// its gold for nothing.
/// </remarks>
public class VaultPositionCompletenessTests
{
    /// <summary>10 g of 24K scrap: 9,850 has taken in at the shop's own milyem, 9,950 in the metal.</summary>
    private static VaultPositionRowDto Scrap(
        bool anchored,
        bool reconciles = true,
        int unsealed = 0
    ) =>
        new(
            "SCRAP:24",
            ValuableKind.ScrapGold,
            null,
            Karat.Karat24,
            null,
            Quantity: 10m,
            PureGoldCost: 9.850m,
            MarketPureGold: 9.950m,
            RealizedPureGold: 0m,
            UnsealedMovementCount: unsealed,
            IsAnchored: anchored,
            AnchoredAt: null,
            ReconcilesWithLedger: reconciles,
            UnitCostPureGold: null
        );

    [Fact]
    public void ScrapOffAFisWithNoAnchor_StatesItsGain()
    {
        // The case a jeweler met: every gram came in on one costed fiş, so the cost is not a guess and
        // there is nothing an anchor could add. 9,950 − 9,850 is the refining margin, and it is the
        // whole reason this row exists.
        var row = Scrap(anchored: false);

        Assert.True(row.IsComplete);
        Assert.Equal(0.100m, row.UnrealizedPureGold);
    }

    [Fact]
    public void AnAnchorChangesNothingWhenTheMovementsAlreadyAccountForEverything()
    {
        Assert.Equal(Scrap(anchored: false).UnrealizedPureGold, Scrap(anchored: true).UnrealizedPureGold);
    }

    [Fact]
    public void MetalThatPredatesTheHistory_StaysSilent()
    {
        // The replay came up short of what the drawer holds, so some of that metal was never costed.
        // Subtracting an incomplete cost from a full market value reports the gap as profit.
        var row = Scrap(anchored: false, reconciles: false);

        Assert.False(row.IsComplete);
        Assert.Null(row.UnrealizedPureGold);
    }

    [Fact]
    public void AMovementWithNoFigureOnIt_StaysSilent()
    {
        var row = Scrap(anchored: true, unsealed: 1);

        Assert.False(row.IsComplete);
        Assert.Null(row.UnrealizedPureGold);
    }

    [Fact]
    public void TotalsFollowTheSameRule_AnAnchorlessDrawerStillAddsUp()
    {
        var totals = new VaultPositionTotalsDto(
            PureGoldCost: 32.221m,
            MarketPureGold: 32.841m,
            RealizedPureGold: 0m,
            UnsealedMovementCount: 0,
            UnanchoredAssetCount: 1,
            UnreconciledAssetCount: 0
        );

        Assert.True(totals.IsComplete);
        Assert.Equal(0.620m, totals.UnrealizedPureGold);
    }

    [Fact]
    public void TotalsStaySilentWhileAnyRowIsUnreconciled()
    {
        var totals = new VaultPositionTotalsDto(
            PureGoldCost: 32.221m,
            MarketPureGold: 32.841m,
            RealizedPureGold: 0m,
            UnsealedMovementCount: 0,
            UnanchoredAssetCount: 0,
            UnreconciledAssetCount: 1
        );

        Assert.False(totals.IsComplete);
        Assert.Null(totals.UnrealizedPureGold);
    }
}
