using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The column that answers a jeweler's oldest question about a drawer: <b>why is this the figure?</b>
/// </summary>
/// <remarks>
/// <para>The shop owner read "Kasada ₺32.000 var" and asked <i>"neden 32.000 var? Onun cevabı da belli
/// değil."</i> Every movement behind it was already recorded — ₺50.000 opening, ₺42.000 from a sale,
/// ₺60.000 out for a hurda — and the screen simply never added them up for him. That drawer is the
/// fixture below.</para>
///
/// <para>The fold is hand-fed rather than driven through a handler: its job is to walk a page that SQL
/// has already ordered and filtered, and the figures it walks from are the caller's contract. Which
/// rows reach it, and in what order, is pinned by the browser pass.</para>
/// </remarks>
public class RunningBalanceTests
{
    private const string Cash = "cash";
    private const string Scrap = "scrap22";

    /// <summary>The drawer the question was asked about, newest first — the order the list reads.</summary>
    private static readonly decimal[] TheDrawersDay = [-60_000m, 42_000m, 50_000m];

    private const decimal HoldsNow = 32_000m;

    /// <summary>
    /// The single-valuable case, spelled the way the screen's asset filter produces it.
    /// </summary>
    private static IReadOnlyList<decimal?> OneValuable(
        IReadOnlyList<decimal> quantities,
        decimal heldNow,
        decimal newerThanPage = 0m
    ) =>
        RunningBalance.Of(
            [.. quantities.Select(q => new RunningBalance.Row<string>(Cash, q))],
            new Dictionary<string, decimal> { [Cash] = heldNow },
            new Dictionary<string, decimal> { [Cash] = newerThanPage }
        );

    [Fact]
    public void FirstPageOfTheWholeLedger_StartsAtWhatTheDrawerHoldsNow()
    {
        // Nothing is newer than the newest row, so the top of the list is today's figure. Anything
        // else and the column would open by disagreeing with the drawer it sits under.
        var balances = OneValuable(TheDrawersDay, HoldsNow);

        Assert.Equal(HoldsNow, balances[0]);
    }

    [Fact]
    public void WalkingDownThePage_AnswersWhyTheDrawerHoldsWhatItHolds()
    {
        // Read bottom to top it is the day itself: opened with 50.000, took 42.000 for the ring,
        // counted out 60.000 for the hurda. Read top to bottom it is the answer to "neden 32.000".
        var balances = OneValuable(TheDrawersDay, HoldsNow);

        Assert.Equal<decimal?[]>([32_000m, 92_000m, 50_000m], [.. balances]);
    }

    [Fact]
    public void EveryRow_IsTheRowBelowItPlusItsOwnMovement()
    {
        // The invariant a jeweler checks by eye on any two consecutive lines. It is the whole promise
        // of the column, so it is asserted as a rule rather than as three numbers.
        var balances = OneValuable(TheDrawersDay, HoldsNow);

        for (var i = 0; i < TheDrawersDay.Length - 1; i++)
            Assert.Equal(balances[i + 1], balances[i] - TheDrawersDay[i]);
    }

    /// <summary>
    /// ⭐ The mixed list, which is what the screen shows until somebody narrows it.
    /// </summary>
    /// <remarks>
    /// The column used to be withheld here entirely, so the figure the screen exists to give was
    /// missing from every visit that did not first pick a valuable. Each valuable walks its own
    /// ladder down its own rows and ignores the ones between; a jeweler reading the cards reads each
    /// figure under the name of the thing it counts.
    /// </remarks>
    [Fact]
    public void AMixedPage_WalksEachValuableDownItsOwnLadder()
    {
        var balances = RunningBalance.Of(
            [
                new(Cash, 2_000m),
                new(Scrap, 2.60m),
                new(Cash, 5_000m),
                new(Scrap, -1.00m),
                new(Cash, 12_000m),
            ],
            new Dictionary<string, decimal> { [Cash] = 53_000m, [Scrap] = 20.00m },
            new Dictionary<string, decimal>()
        );

        Assert.Equal<decimal?[]>(
            [53_000m, 20.00m, 51_000m, 17.40m, 46_000m],
            [.. balances]
        );
    }

    [Fact]
    public void AMixedPage_CountsEachValuablesOwnNewerMovements()
    {
        // Page two, or a date filter. Each valuable unwinds by its own newer total; sharing one would
        // subtract the day's cash from a gram count.
        var balances = RunningBalance.Of(
            [new(Cash, 100m), new(Scrap, 5m)],
            new Dictionary<string, decimal> { [Cash] = 320m, [Scrap] = 40m },
            new Dictionary<string, decimal> { [Cash] = 200m, [Scrap] = 10m }
        );

        Assert.Equal<decimal?[]>([120m, 30m], [.. balances]);
    }

    [Fact]
    public void AValuableTheDrawerHasNoBalanceRowFor_GetsNoFigureRatherThanZero()
    {
        // Nothing to count back from. Zero would be an assertion the data does not support, and the
        // row is complete without the figure — the screen simply does not print it.
        var balances = RunningBalance.Of(
            [new(Cash, 100m), new(Scrap, 5m)],
            new Dictionary<string, decimal> { [Cash] = 320m },
            new Dictionary<string, decimal>()
        );

        Assert.Equal<decimal?[]>([320m, null], [.. balances]);
    }

    [Fact]
    public void ALaterPage_StartsBelowTheCurrentBalanceByEverythingNewerThanIt()
    {
        // Page two of a busy drawer. Without the second figure the column would restart at today's
        // balance every page, and page two would claim the drawer stood at 320 in March.
        var balances = OneValuable([100m, -40m], heldNow: 320m, newerThanPage: 200m);

        Assert.Equal<decimal?[]>([120m, 20m], [.. balances]);
    }

    [Fact]
    public void UnderADateFilter_TheHiddenMovementsStillCount()
    {
        // ⭐ The scenario the whole design exists for. A March-only filter hides April, but April
        // happened: the drawer stood at 500 after that March row and the screen must say 500. Made
        // relative to the filter it would say 120 — a drawer that never existed, printed with a
        // confidence nothing on screen contradicts.
        var marchRows = new[] { 80m, 40m };

        var filtered = OneValuable(marchRows, heldNow: 620m, newerThanPage: 120m);

        Assert.Equal<decimal?[]>([500m, 420m], [.. filtered]);

        // And the same rows read the same way with the filter off, which is what makes the figure a
        // fact about the drawer rather than about the query.
        var unfiltered = OneValuable([120m, .. marchRows], heldNow: 620m);

        Assert.Equal(filtered, unfiltered.Skip(1));
    }

    [Fact]
    public void ADrawerThatWasEmptied_LandsOnZero()
    {
        // A valuable the shop has sold out of. Its balance row survives — that is what keeps the
        // history addressable — so the column still walks, and the last row plus its own movement is
        // the nought the drawer started from.
        var balances = OneValuable([-15m, 10m, 5m], heldNow: 0m);

        Assert.Equal<decimal?[]>([0m, 15m, 5m], [.. balances]);
        Assert.Equal(0m, balances[^1] - 5m);
    }

    [Fact]
    public void AReversal_MovesTheBalanceBackTheWayItCame()
    {
        // A cancelled fiş writes an opposing movement rather than deleting the original, so both legs
        // are on the page and the column has to come back to where it started.
        var balances = OneValuable([25m, -25m], heldNow: 900m);

        Assert.Equal<decimal?[]>([900m, 875m], [.. balances]);
        Assert.Equal(900m, balances[^1] + 25m);
    }

    [Fact]
    public void TwoHundredKurusSteps_DriftByNothing()
    {
        // Proof that nothing rounds. Routed through the module's three-decimal Round — which is for
        // computed fine-metal grams, not for money — this would still land on a plausible figure, and
        // the shop would find it by counting the till.
        var pennies = Enumerable.Repeat(0.01m, 200).ToArray();

        var balances = OneValuable(pennies, heldNow: 2m);

        Assert.Equal(2m, balances[0]);
        Assert.Equal(0.01m, balances[^1]);
        Assert.Equal(0m, balances[^1] - 0.01m);
    }

    [Fact]
    public void AnEmptyPage_YieldsNoBalances()
    {
        // A filter that matched nothing. An empty answer rather than a row of noughts, which would be
        // a claim that something happened and came to zero.
        Assert.Empty(OneValuable([], heldNow: 32_000m));
    }
}
