using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins what re-basing a cost books — the one figure on the position screen a jeweler could move by
/// typing.
/// </summary>
/// <remarks>
/// The gap between the old basis and the new one is profit either way: banked when the basis rises,
/// lost when it falls. Absorbing it into the new basis instead would let a good month be erased by
/// typing a bigger number, or invented by typing a smaller, with nothing downstream to disagree.
/// </remarks>
public class VaultCostBasisTests
{
    private static readonly ValuableRef Scrap22K = ValuableRef.ScrapGold(Karat.Karat22);
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    /// <summary>The ledger's newest movement when the anchor was declared. Not what these cases are about.</summary>
    private const int SettledThrough = 4_100;

    /// <summary>
    /// 47,300 g of has, valued three ways at a 7.000 ₺ gram — the figures every case below uses.
    /// <code>
    /// 5.000 a gram → 47,300 × 5.000 ÷ 7.000 = 33,786 has
    /// 5.500 a gram → 47,300 × 5.500 ÷ 7.000 = 37,164 has
    /// 6.500 a gram → 47,300 × 6.500 ÷ 7.000 = 43,921 has
    /// </code>
    /// </summary>
    private const decimal Held = 47.300m;

    private const decimal At5000 = 33.786m;
    private const decimal At5500 = 37.164m;
    private const decimal At6500 = 43.921m;

    private static VaultCostBasis Declare(decimal cost, decimal? previous, decimal quantity = Held) =>
        VaultCostBasis.Declare(Scrap22K, Now, SettledThrough, quantity, cost, previous, "dönem kapanışı");

    /// <summary>
    /// An anchor settles every arrival nobody priced — the whole reason the position screen sends a
    /// jeweler looking at a dash to declare one.
    /// </summary>
    /// <remarks>
    /// The count does not go to zero because those movements are forgiven. It goes to zero because
    /// the declaration states the cost outright, so what any one of them cost stops mattering. Before
    /// this figure existed the command wrote its row and left the live position untouched: the dash
    /// stayed, and the screen's own advice did nothing.
    /// </remarks>
    [Fact]
    public void AnAnchor_SettlesEveryArrivalNobodyPriced()
    {
        var anchor = Declare(At5500, previous: null);

        Assert.Equal(new VaultPosition(Held, At5500, UnsealedMovementCount: 0), anchor.Settles);
    }

    /// <summary>
    /// A valuable the shop has stopped carrying settles at nothing, and the position has to follow it
    /// down. Left at its old figure the next gram in would inherit a cost the metal never had.
    /// </summary>
    [Fact]
    public void AnEmptiedValuable_SettlesAtNothing()
    {
        var anchor = Declare(cost: 0m, previous: At5500, quantity: 0m);

        Assert.Equal(VaultPosition.Empty, anchor.Settles);
    }
    [Fact]
    public void TheFirstDeclaration_BooksNothing()
    {
        // An opening balance, not a period close. There is no earlier basis it moved away from, and
        // the zero it would otherwise be measured against is the absence of an answer rather than an
        // answer of nothing — without this a shop entering its opening stock books the whole value of
        // its vaults as profit earned on day one.
        var opening = Declare(cost: At5500, previous: null);

        Assert.Equal(At5500, opening.PureGoldCost);
        Assert.Equal(0m, opening.RealizedPureGold);
    }

    [Fact]
    public void RaisingTheBasis_BanksTheDifference()
    {
        // Marked up from 5.500 a gram to 6.500. The 6,757 between them — 47.300 ₺ at that rate — is
        // what the shop banked by saying so.
        var closed = Declare(cost: At6500, previous: At5500);

        Assert.Equal(6.757m, closed.RealizedPureGold);
    }

    [Fact]
    public void LoweringTheBasis_BooksALoss()
    {
        // Marked down from 5.500 to 5.000 a gram. Symmetric, and signed the way every other figure in
        // the app is signed: down is worse.
        var closed = Declare(cost: At5000, previous: At5500);

        Assert.Equal(-3.378m, closed.RealizedPureGold);
    }

    [Fact]
    public void RestatingTheSameBasis_BooksNothing()
    {
        // Closing a period that moved nothing is a real thing to record, and it has to book no profit
        // rather than a profit of none.
        var closed = Declare(cost: At5500, previous: At5500);

        Assert.Equal(0m, closed.RealizedPureGold);
    }

    [Fact]
    public void SettlingAnEmptiedValuable_ReleasesWhatItHeld()
    {
        // The shop sold out of 22K and closes the line at zero. The cost that left with the metal has
        // to land somewhere, and this is where.
        var closed = Declare(cost: 0m, previous: 12.5m, quantity: 0m);

        Assert.Equal(0m, closed.PureGoldCost);
        Assert.Equal(-12.5m, closed.RealizedPureGold);
    }

    [Fact]
    public void ANegativeCost_IsRefused()
    {
        // Metal cannot have cost less than nothing to acquire. A sign typed into a price box is the
        // easiest way to invent profit, so it never reaches the table.
        Assert.Throws<ArgumentOutOfRangeException>(() => Declare(cost: -1m, previous: null));
    }

    [Fact]
    public void AReasonlessDeclaration_IsRefused()
    {
        // Six months on, this is the only thing that explains the figure it booked.
        Assert.Throws<ArgumentException>(
            () => VaultCostBasis.Declare(Scrap22K, Now, SettledThrough, Held, At5500, null, "   ")
        );
    }

    [Fact]
    public void TheUnitCost_IsDerivedAndSurvivesAnEmptyHolding()
    {
        Assert.Equal(1m, Declare(cost: 33m, previous: null, quantity: 33m).UnitCostPureGold);

        // No division by zero on a settled line — there is nothing left to average.
        Assert.Equal(0m, Declare(cost: 0m, previous: null, quantity: 0m).UnitCostPureGold);
    }
}
