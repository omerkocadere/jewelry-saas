using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// One (month, dimension value) cell of a sales cross-tab, in the shape all four dimensions share.
/// </summary>
/// <param name="Id">Purity value, CategoryId, StoreId or UserId; null when the dimension has none.</param>
/// <param name="Label">Server-supplied display text — see <see cref="SalesSeriesDto.Label"/>.</param>
/// <param name="Count">Pieces sold: every goods line of the cell, shelf piece or valuable.</param>
/// <param name="Gold">
/// Summed has altın, straight out of SQL — <c>null</c> when nothing in the cell could be valued, which
/// is nought grams valued and folded in as such below.
/// </param>
/// <param name="Silver"><inheritdoc cref="Gold"/></param>
/// <param name="ShelfCount">
/// The part of <paramref name="Count"/> that came off the shelf — barcoded pieces — which is the only
/// part stock can be set beside.
/// </param>
/// <param name="ShelfGold">The part of <paramref name="Gold"/> the shelf pieces carried.</param>
/// <param name="ShelfSilver">The part of <paramref name="Silver"/> the shelf pieces carried.</param>
/// <param name="Days">Summed shelf life of those shelf pieces, never averaged — see <see cref="SalesWindow"/>.</param>
/// <param name="Valuable">
/// The valuable a goods row stands for, or <c>null</c> — for a shelf category, and on every other
/// dimension.
/// </param>
internal sealed record SalesCrossTabCell(
    int Year,
    int Month,
    int? Id,
    string Label,
    int Count,
    decimal? Gold,
    decimal? Silver,
    int ShelfCount,
    decimal? ShelfGold,
    decimal? ShelfSilver,
    long Days,
    ValuableKind? Valuable = null
);

/// <summary>
/// The report's calendar and the pivot that depends on it: 24 consecutive UTC months ending with
/// the current one, and the mapping from a cross-tab's cells onto that fixed grid.
/// </summary>
/// <remarks>
/// Split out of the handler because it is the only part with rules worth testing on their own — the
/// December-to-January rollover, the seller-rename fold, the top-N fold — while the handler around
/// it is EF query plumbing.
/// </remarks>
internal sealed class SalesWindow
{
    /// <summary>Buckets in the window: 12 to plot, 12 more to compare each of them against a year earlier.</summary>
    public const int MonthCount = 24;

    /// <summary>Buckets the UI plots, and the window every scalar total covers.</summary>
    public const int DisplayMonths = 12;

    private const int FirstDisplayed = MonthCount - DisplayMonths;

    private readonly Dictionary<(int Year, int Month), int> index;

    /// <param name="now">
    /// The current instant. Its calendar month is the last bucket; the window opens
    /// <see cref="MonthCount"/> − 1 months earlier.
    /// </param>
    public SalesWindow(DateTimeOffset now)
    {
        // Buckets are UTC calendar months, so a 01:00 Istanbul sale lands in the previous month.
        // Accepted rather than corrected: the app has no timezone concept and every day filter on a
        // fiş list already cuts on UTC — a magic +3h here would only make the report disagree with
        // the list of fişler it counts.
        Start = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(-(MonthCount - 1));

        Months = [.. Enumerable.Range(0, MonthCount).Select(i => Start.AddMonths(i)).Select(d => (d.Year, d.Month))];

        index = Months.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i);
    }

    /// <summary>Midnight UTC on the first day of the oldest bucket — the query's <c>OccurredAt</c> cutoff.</summary>
    public DateTimeOffset Start { get; }

    /// <summary>The 24 buckets, oldest first.</summary>
    public IReadOnlyList<(int Year, int Month)> Months { get; }

    /// <summary>
    /// Position of a year/month in the window, or false when it falls outside — which happens for a
    /// sale timestamped after "now" (clock skew). Dropping those keeps every array exactly
    /// <see cref="MonthCount"/> long, which all consumers rely on.
    /// </summary>
    public bool TryIndexOf(int year, int month, out int bucket) => index.TryGetValue((year, month), out bucket);

    /// <summary>True for the last <see cref="DisplayMonths"/> buckets — the ones totals are taken over.</summary>
    public static bool IsDisplayed(int bucket) => bucket >= FirstDisplayed;

    /// <summary>Pivots cross-tab cells onto the fixed month grid, ranked for the ranking table.</summary>
    /// <param name="ordinal">
    /// True for purity, whose values have a natural order (8K before 14K), so the rows are sorted by
    /// value rather than by volume. False for the nominal dimensions, which stay in rank order — that
    /// is the order the ranking table wants.
    /// </param>
    /// <param name="deletedIds">
    /// Seller IDs whose account has been deleted, so the client can mark the row. Supplied only for
    /// the seller dimension; the other three have no user behind them.
    /// </param>
    public List<SalesSeriesDto> BuildSeries(
        IEnumerable<SalesCrossTabCell> cells,
        bool ordinal,
        IReadOnlySet<int>? deletedIds = null
    )
    {
        Dictionary<string, SeriesAccumulator> accumulators = new(StringComparer.Ordinal);

        foreach (var cell in cells)
        {
            if (!TryIndexOf(cell.Year, cell.Month, out var bucket))
                continue;

            // Keyed on identity, not on the display name. A fiş's SellerFullName is a snapshot taken
            // as it was rung up, so a seller renamed between two sales arrives as two grouped rows and
            // has to be folded back into one here. Deleting a seller does not break that: users are
            // soft-deleted, so the fiş keeps its SellerId and the fold still works. The
            // name fallback is for rows that never had an id — the no-purity bucket, a seller whose
            // account is gone, and a valuable, which is told from the next one by its kind and its coin.
            var key = cell.Id.HasValue ? $"#{cell.Id.Value}" : $"~{(int?)cell.Valuable}~{cell.Label}";

            if (!accumulators.TryGetValue(key, out var accumulator))
            {
                accumulator = new SeriesAccumulator { Id = cell.Id, Valuable = cell.Valuable };
                accumulators[key] = accumulator;
            }

            accumulator.Add(bucket, cell);
        }

        List<SeriesAccumulator> ranked = [.. accumulators.Values.OrderByDescending(a => a.RecentCount)];
        IEnumerable<SeriesAccumulator> ordered = ordinal ? ranked.OrderBy(a => a.Id ?? int.MaxValue) : ranked;

        return [.. ordered.Select(a => a.ToDto(deletedIds))];
    }

    /// <summary>
    /// Accumulates one series across the 24 buckets. Sums of days are carried, never averages: the
    /// mean of per-month means is not the mean, so the division happens once at the end.
    /// </summary>
    private sealed class SeriesAccumulator
    {
        private int labelStamp = int.MinValue;

        public int? Id { get; init; }

        public ValuableKind? Valuable { get; init; }

        public string Label { get; private set; } = string.Empty;

        public int RecentCount { get; private set; }

        private int[] Counts { get; } = new int[MonthCount];
        private decimal[] Gold { get; } = new decimal[MonthCount];
        private decimal[] Silver { get; } = new decimal[MonthCount];
        private decimal RecentGold { get; set; }
        private decimal RecentSilver { get; set; }
        private int RecentShelfCount { get; set; }
        private decimal RecentShelfGold { get; set; }
        private decimal RecentShelfSilver { get; set; }
        private long RecentDays { get; set; }

        public void Add(int bucket, SalesCrossTabCell cell)
        {
            Counts[bucket] += cell.Count;
            Gold[bucket] += cell.Gold ?? 0m;
            Silver[bucket] += cell.Silver ?? 0m;

            // Newest snapshot wins, so a renamed seller shows the name they go by now.
            var stamp = (cell.Year * 12) + cell.Month;

            if (stamp > labelStamp && cell.Label.Length > 0)
            {
                labelStamp = stamp;
                Label = cell.Label;
            }

            if (IsDisplayed(bucket))
            {
                RecentCount += cell.Count;
                RecentGold += cell.Gold ?? 0m;
                RecentSilver += cell.Silver ?? 0m;
                RecentShelfCount += cell.ShelfCount;
                RecentShelfGold += cell.ShelfGold ?? 0m;
                RecentShelfSilver += cell.ShelfSilver ?? 0m;
                RecentDays += cell.Days;
            }
        }

        public SalesSeriesDto ToDto(IReadOnlySet<int>? deletedIds) =>
            new()
            {
                Id = Id,
                IsDeleted = Id.HasValue && deletedIds?.Contains(Id.Value) == true,
                Valuable = Valuable,
                Label = Label,
                TotalSaleCount = RecentCount,
                TotalFineValueGoldGrams = FineTotal.Of(RecentGold),
                TotalFineValueSilverGrams = FineTotal.Of(RecentSilver),
                ShelfSaleCount = RecentShelfCount,
                ShelfFineValueGoldGrams = FineTotal.Of(RecentShelfGold),
                ShelfFineValueSilverGrams = FineTotal.Of(RecentShelfSilver),
                // Over the shelf pieces alone: a coin out of the drawer stood on no shelf, and counted in
                // the divisor it would shorten every row it was sold beside.
                AverageDaysToSell = RecentShelfCount > 0 ? (double)RecentDays / RecentShelfCount : null,
                MonthlySaleCounts = [.. Counts],
                MonthlyFineValueGoldGrams = [.. Gold.Select(v => FineTotal.Of(v))],
                MonthlyFineValueSilverGrams = [.. Silver.Select(v => FineTotal.Of(v))],
            };
    }
}
