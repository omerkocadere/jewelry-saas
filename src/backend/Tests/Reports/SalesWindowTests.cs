using KuyumSmart.Application.Reports.GetSalesReport;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Covers the sales report's calendar and pivot. The handler around it is EF query plumbing that
/// only a database can exercise; everything with a rule worth breaking lives here.
/// </summary>
public class SalesWindowTests
{
    private static SalesCrossTabCell Cell(
        int year,
        int month,
        int? id,
        string label,
        int count = 1,
        decimal gold = 0m,
        decimal silver = 0m,
        long days = 0,
        int? shelfCount = null
    ) =>
        // Off the shelf unless a test says otherwise: every piece of the cell is a barcoded one, so its
        // shelf figures are its figures.
        new(
            year,
            month,
            id,
            label,
            count,
            gold,
            silver,
            shelfCount ?? count,
            shelfCount is 0 ? 0m : gold,
            shelfCount is 0 ? 0m : silver,
            days
        );

    // ============================================================
    // Calendar
    // ============================================================

    [Fact]
    public void Window_SpansTwentyFourMonths_EndingWithTheCurrentOne()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 10, 13, 45, 0, TimeSpan.Zero));

        Assert.Equal(SalesWindow.MonthCount, window.Months.Count);
        Assert.Equal((2024, 9), window.Months[0]);
        Assert.Equal((2026, 8), window.Months[^1]);
    }

    [Fact]
    public void Start_IsMidnightOnTheFirstOfTheOldestBucket_NotTwentyThreeMonthsBeforeToday()
    {
        // The 10th of the month must not leak into the cutoff, or the oldest bucket would be a
        // partial month and the year-over-year pair would compare 31 days against 21.
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 10, 13, 45, 0, TimeSpan.Zero));

        Assert.Equal(new DateTimeOffset(2024, 9, 1, 0, 0, 0, TimeSpan.Zero), window.Start);
    }

    [Fact]
    public void Window_RollsOverTheYearBoundary()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal((2024, 2), window.Months[0]);
        Assert.Equal((2026, 1), window.Months[^1]);

        // December of the preceding year sits immediately before January.
        Assert.True(window.TryIndexOf(2025, 12, out var december));
        Assert.True(window.TryIndexOf(2026, 1, out var january));
        Assert.Equal(december + 1, january);
    }

    [Fact]
    public void TryIndexOf_RejectsMonthsOutsideTheWindow()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.False(window.TryIndexOf(2024, 8, out _)); // one month too old
        Assert.False(window.TryIndexOf(2026, 9, out _)); // clock skew into the future
    }

    [Fact]
    public void IsDisplayed_CoversExactlyTheNewerHalf()
    {
        var displayed = Enumerable.Range(0, SalesWindow.MonthCount).Count(SalesWindow.IsDisplayed);

        Assert.Equal(SalesWindow.DisplayMonths, displayed);
        Assert.False(SalesWindow.IsDisplayed(SalesWindow.MonthCount - SalesWindow.DisplayMonths - 1));
        Assert.True(SalesWindow.IsDisplayed(SalesWindow.MonthCount - SalesWindow.DisplayMonths));
    }

    // ============================================================
    // Pivot
    // ============================================================

    [Fact]
    public void BuildSeries_ZeroFillsEveryBucket_AndAlignsWithTheCalendar()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = Assert.Single(window.BuildSeries([Cell(2026, 8, 1, "Ring", count: 3)], ordinal: false));

        Assert.Equal(SalesWindow.MonthCount, series.MonthlySaleCounts.Count);
        Assert.Equal(SalesWindow.MonthCount, series.MonthlyFineValueGoldGrams.Count);
        Assert.Equal(SalesWindow.MonthCount, series.MonthlyFineValueSilverGrams.Count);
        Assert.Equal(3, series.MonthlySaleCounts[^1]);
        Assert.Equal(3, series.MonthlySaleCounts.Sum());
    }

    [Fact]
    public void BuildSeries_DropsCellsOutsideTheWindow_RatherThanThrowing()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = window.BuildSeries([Cell(2026, 9, 1, "Ring")], ordinal: false);

        Assert.Empty(series);
    }

    [Fact]
    public void Totals_CoverTheDisplayedWindowOnly_WhileTheArraysCarryBoth()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = Assert.Single(
            window.BuildSeries(
                [
                    Cell(2024, 9, 1, "Ring", count: 5, gold: 10m, days: 500), // oldest bucket — comparison half
                    Cell(2026, 8, 1, "Ring", count: 2, gold: 4m, days: 40), // newest bucket — displayed half
                ],
                ordinal: false
            )
        );

        Assert.Equal(7, series.MonthlySaleCounts.Sum());
        Assert.Equal(2, series.TotalSaleCount);
        Assert.Equal(4m, series.TotalFineValueGoldGrams);
        Assert.Equal(20d, series.AverageDaysToSell);
    }

    [Fact]
    public void AverageDaysToSell_DividesOnce_InsteadOfAveragingMonthlyAverages()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        // 1 sale at 100 days and 9 at 10 days. The mean is 19, not 55 (the mean of the two months).
        var series = Assert.Single(
            window.BuildSeries(
                [Cell(2026, 7, 1, "Ring", count: 1, days: 100), Cell(2026, 8, 1, "Ring", count: 9, days: 90)],
                ordinal: false
            )
        );

        Assert.Equal(19d, series.AverageDaysToSell);
    }

    [Fact]
    public void AverageDaysToSell_IsNull_WhenNothingSoldInTheDisplayedWindow()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = Assert.Single(window.BuildSeries([Cell(2024, 9, 1, "Ring", count: 4, days: 80)], ordinal: false));

        Assert.Null(series.AverageDaysToSell);
        Assert.Equal(0, series.TotalSaleCount);
    }

    // ============================================================
    // Seller identity
    // ============================================================

    [Fact]
    public void RenamedSeller_FoldsIntoOneRow_UnderTheNewestName()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        // Same user id, two snapshot names — SoldByUserFullName is written at sale time.
        var series = Assert.Single(
            window.BuildSeries(
                [Cell(2026, 6, 7, "Ayşe Yılmaz", count: 2), Cell(2026, 8, 7, "Ayşe Demir", count: 3)],
                ordinal: false
            )
        );

        Assert.Equal(7, series.Id);
        Assert.Equal("Ayşe Demir", series.Label);
        Assert.Equal(5, series.TotalSaleCount);
    }

    [Fact]
    public void NullIdRows_StayApartByLabel()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        // Deleting a seller does NOT produce this shape — users are soft-deleted, so SoldByUserId
        // survives and the ON DELETE SET NULL never fires. A null id means a sale recorded before
        // sale metadata existed, or (in ByPurity) the no-purity bucket. Those still have to stay apart.
        var series = window.BuildSeries(
            [Cell(2026, 8, null, "Ali", count: 2), Cell(2026, 8, null, "Veli", count: 1)],
            ordinal: false
        );

        Assert.Equal(2, series.Count);
        Assert.Equal(["Ali", "Veli"], series.Select(s => s.Label));
    }

    [Fact]
    public void BuildSeries_FlagsDeletedSellers_ById()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = window.BuildSeries(
            [Cell(2026, 8, 7, "Ayşe", count: 5), Cell(2026, 8, 8, "Mehmet", count: 3)],
            ordinal: false,
            deletedIds: new HashSet<int> { 8 }
        );

        Assert.Equal([false, true], series.Select(s => s.IsDeleted));
        // The name is the sale-time snapshot and survives the deletion — that is the whole point.
        Assert.Equal("Mehmet", series[1].Label);
    }

    [Fact]
    public void RenamedDeletedSeller_FoldsIntoOneFlaggedRow()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = Assert.Single(
            window.BuildSeries(
                [Cell(2026, 6, 7, "Ayşe Yılmaz", count: 2), Cell(2026, 8, 7, "Ayşe Demir", count: 3)],
                ordinal: false,
                deletedIds: new HashSet<int> { 7 }
            )
        );

        Assert.True(series.IsDeleted);
        Assert.Equal("Ayşe Demir", series.Label);
        Assert.Equal(5, series.TotalSaleCount);
    }

    [Fact]
    public void BuildSeries_LeavesIsDeletedFalse_WhenNoSetIsSupplied()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        // Purity, category and store pass no set — there is no user behind those rows.
        var series = window.BuildSeries([Cell(2026, 8, 14, "14", count: 3)], ordinal: true);

        Assert.All(series, s => Assert.False(s.IsDeleted));
    }

    // ============================================================
    // Ordering
    // ============================================================

    [Fact]
    public void Ordinal_SortsByPurityValue_WithTheNoPurityBucketLast()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = window.BuildSeries(
            [
                Cell(2026, 8, null, string.Empty, count: 50), // FixedCost — biggest, but has no purity
                Cell(2026, 8, 925, "925", count: 3),
                Cell(2026, 8, 14, "14", count: 1),
                Cell(2026, 8, 22, "22", count: 40),
            ],
            ordinal: true
        );

        Assert.Equal([14, 22, 925, null], series.Select(s => s.Id));
    }

    [Fact]
    public void Nominal_SortsByVolume_SoTheRankingTableReadsTopDown()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = window.BuildSeries(
            [Cell(2026, 8, 1, "Ring", count: 2), Cell(2026, 8, 2, "Necklace", count: 9)],
            ordinal: false
        );

        Assert.Equal(["Necklace", "Ring"], series.Select(s => s.Label));
    }

    [Fact]
    public void Ranking_UsesTheDisplayedWindow_NotTheWholeTwentyFourMonths()
    {
        var window = new SalesWindow(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));

        var series = window.BuildSeries(
            [
                Cell(2024, 9, 1, "Faded", count: 500), // huge, but entirely in the comparison half
                Cell(2026, 8, 2, "Current", count: 5),
            ],
            ordinal: false
        );

        Assert.Equal(["Current", "Faded"], series.Select(s => s.Label));
    }
}
