using System.Globalization;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// One (seller × goods × store × purity) cell of the period query, with its totals for each of the
/// three pulse periods.
/// </summary>
/// <remarks>
/// <inheritdoc cref="GetSalesReportQueryHandler.MeasuredSale" path="/remarks/b"/> Same reason as
/// <see cref="GetSalesReportQueryHandler.MeasuredSale"/>: EF resolves the grouped projection through a
/// <c>MemberInit</c>, so these are init properties and the query writes them with an object initializer.
/// </remarks>
internal sealed class PeriodCell
{
    /// <summary>Null for a fiş rung up by an account since removed.</summary>
    public int? SellerId { get; init; }

    /// <summary>The seller's name as snapshotted at sale time. Empty when the account had no name.</summary>
    public string SellerName { get; init; } = string.Empty;

    /// <summary>The shelf piece's category — <c>null</c> for a valuable out of the drawer.</summary>
    public int? CategoryId { get; init; }

    /// <summary>The valuable sold — <c>null</c> for a barcoded piece off the shelf.</summary>
    public ValuableKind? Valuable { get; init; }

    /// <summary>Which coin, when <see cref="Valuable"/> is one.</summary>
    public int? GoldCoinId { get; init; }

    public int StoreId { get; init; }

    /// <summary>Null for a fixed-cost piece, which has no purity at all — and for a coin, whose catalog row carries it.</summary>
    public Karat? Purity { get; init; }

    /// <summary>The newest sale in the cell — which of a renamed seller's two names is the current one.</summary>
    public DateTimeOffset LastSoldAt { get; init; }

    public int DayCount { get; init; }

    /// <summary><c>null</c> when nothing in the cell could be valued — nought grams, folded in as such.</summary>
    public decimal? DayGold { get; init; }

    /// <inheritdoc cref="DayGold"/>
    public decimal? DaySilver { get; init; }

    /// <summary><c>null</c> when nothing in the cell was sold in the report's currency — nought, folded in as such.</summary>
    public decimal? DayRevenue { get; init; }

    /// <summary>What the cell's pieces weighed, in grams — <c>null</c> when none of them had a weight (a coin, a watch).</summary>
    public decimal? DayGrams { get; init; }

    public int WeekCount { get; init; }

    /// <inheritdoc cref="DayGold"/>
    public decimal? WeekGold { get; init; }

    /// <inheritdoc cref="DayGold"/>
    public decimal? WeekSilver { get; init; }

    /// <inheritdoc cref="DayRevenue"/>
    public decimal? WeekRevenue { get; init; }

    /// <inheritdoc cref="DayGrams"/>
    public decimal? WeekGrams { get; init; }

    public int MonthCount { get; init; }

    /// <inheritdoc cref="DayGold"/>
    public decimal? MonthGold { get; init; }

    /// <inheritdoc cref="DayGold"/>
    public decimal? MonthSilver { get; init; }

    /// <inheritdoc cref="DayRevenue"/>
    public decimal? MonthRevenue { get; init; }

    /// <inheritdoc cref="DayGrams"/>
    public decimal? MonthGrams { get; init; }
}

/// <summary>
/// The fold from the period query's cells onto the four lists the dashboard's period report prints.
/// </summary>
/// <remarks>
/// Sibling of <see cref="SalesWindow"/> and <see cref="SalesCalendar"/>, split out for the same reason:
/// the rules worth testing on their own — the seller-rename fold, the nameless-seller split, which
/// dimension may carry a deleted mark, where a coin is listed — live here, and the handler around them
/// is EF query plumbing.
/// </remarks>
internal static class PeriodBreakdown
{
    /// <param name="cells">Every cell that traded since the earliest of the three period starts.</param>
    /// <param name="categoryCodes"><c>Category.Code</c> by id — the catalog, which the period query does not join.</param>
    /// <param name="coins">The coin catalog by id: what names a coin's row, and what hallmarks it.</param>
    /// <param name="storeNames">
    /// Store name by id — or <c>null</c> when the request filtered to one store, which leaves the store
    /// list empty.
    /// </param>
    /// <param name="deletedSellerIds">Sellers whose account has been deleted, so the client can mark the row.</param>
    public static SalesPeriodBreakdownDto Build(
        IReadOnlyCollection<PeriodCell> cells,
        IReadOnlyDictionary<int, string> categoryCodes,
        IReadOnlyDictionary<int, SoldCoin> coins,
        IReadOnlyDictionary<int, string>? storeNames,
        IReadOnlySet<int> deletedSellerIds
    ) =>
        new()
        {
            // What was sold: a shelf piece under its category, a valuable under itself — a çeyrek is a
            // row of its own beside the necklaces, which is how a jeweler says what the day sold.
            ByCategory = Fold(
                cells,
                c => c.CategoryId is { } id ? $"#{id}" : $"~{(int?)c.Valuable}~{c.GoldCoinId}",
                c => c.CategoryId,
                c => SoldGoods.Label(c.CategoryId, c.GoldCoinId, categoryCodes, coins),
                valuableOf: c => c.Valuable
            ),
            // The karat number *is* the purity label, as on the twelve-month rows; a fixed-cost piece
            // has neither and the client names that bucket. A coin is listed under its catalog hallmark.
            ByPurity = Fold(
                cells,
                c => $"#{(int?)SoldGoods.Purity(c.Purity, c.GoldCoinId, coins)}",
                c => (int?)SoldGoods.Purity(c.Purity, c.GoldCoinId, coins),
                c =>
                    ((int?)SoldGoods.Purity(c.Purity, c.GoldCoinId, coins))?.ToString(CultureInfo.InvariantCulture)
                    ?? string.Empty
            ),
            // Keyed on the account where there is one, so a seller renamed between two sales is one row;
            // and on the snapshot name where there is not, so two people who have both left are not
            // summed into a total neither of them earned. The same fold SalesWindow makes by month.
            BySeller = Fold(
                cells,
                c => c.SellerId.HasValue ? $"#{c.SellerId.Value}" : $"~{c.SellerName}",
                c => c.SellerId,
                c => c.SellerName,
                deletedSellerIds
            ),
            ByStore = storeNames is null
                ? []
                : Fold(
                    cells,
                    c => $"#{c.StoreId}",
                    c => c.StoreId,
                    c => storeNames.GetValueOrDefault(c.StoreId, string.Empty)
                ),
        };

    /// <summary>The cells summed along one dimension, in id order with the id-less rows last.</summary>
    /// <param name="deletedIds">Supplied only for the seller dimension — the other three have no user behind them.</param>
    /// <param name="valuableOf">Supplied only for the goods dimension — the one whose rows can be a valuable.</param>
    private static List<PeriodBreakdownRowDto> Fold(
        IReadOnlyCollection<PeriodCell> cells,
        Func<PeriodCell, string> keyOf,
        Func<PeriodCell, int?> idOf,
        Func<PeriodCell, string> labelOf,
        IReadOnlySet<int>? deletedIds = null,
        Func<PeriodCell, ValuableKind?>? valuableOf = null
    )
    {
        Dictionary<string, RowAccumulator> accumulators = new(StringComparer.Ordinal);

        foreach (var cell in cells)
        {
            var key = keyOf(cell);

            if (!accumulators.TryGetValue(key, out var accumulator))
            {
                accumulator = new RowAccumulator { Id = idOf(cell), Valuable = valuableOf?.Invoke(cell) };
                accumulators[key] = accumulator;
            }

            accumulator.Add(cell, labelOf(cell));
        }

        // Id order is only a stable one: which row leads depends on the period and the metric the reader
        // picks, so the client ranks. It is also the order purity is read in.
        return
        [
            .. accumulators
                .Values.OrderBy(a => a.Id ?? int.MaxValue)
                .ThenBy(a => a.Valuable)
                .ThenBy(a => a.Label, StringComparer.Ordinal)
                .Select(a => a.ToDto(deletedIds)),
        ];
    }

    private sealed class RowAccumulator
    {
        private DateTimeOffset labelStamp = DateTimeOffset.MinValue;
        private PeriodSum day;
        private PeriodSum week;
        private PeriodSum month;

        public int? Id { get; init; }

        public ValuableKind? Valuable { get; init; }

        public string Label { get; private set; } = string.Empty;

        public void Add(PeriodCell cell, string label)
        {
            day = day.Plus(cell.DayCount, cell.DayGold, cell.DaySilver, cell.DayRevenue, cell.DayGrams);
            week = week.Plus(cell.WeekCount, cell.WeekGold, cell.WeekSilver, cell.WeekRevenue, cell.WeekGrams);
            month = month.Plus(cell.MonthCount, cell.MonthGold, cell.MonthSilver, cell.MonthRevenue, cell.MonthGrams);

            // Newest snapshot wins, so a renamed seller shows the name they go by now.
            if (cell.LastSoldAt > labelStamp && label.Length > 0)
            {
                labelStamp = cell.LastSoldAt;
                Label = label;
            }
        }

        public PeriodBreakdownRowDto ToDto(IReadOnlySet<int>? deletedIds) =>
            new()
            {
                Id = Id,
                IsDeleted = Id.HasValue && deletedIds?.Contains(Id.Value) == true,
                Valuable = Valuable,
                Label = Label,
                Day = day.ToDto(),
                Week = week.ToDto(),
                Month = month.ToDto(),
            };
    }

    /// <summary>
    /// One period's running sums. A <c>null</c> has is nought grams valued — see <see cref="FineTotal"/> — and a
    /// <c>null</c> revenue is nought in the report's currency: every sale behind it was rung up in another.
    /// </summary>
    private readonly record struct PeriodSum(int Count, decimal Gold, decimal Silver, decimal Revenue, decimal Grams)
    {
        public PeriodSum Plus(int count, decimal? gold, decimal? silver, decimal? revenue, decimal? grams) =>
            new(
                Count + count,
                Gold + (gold ?? 0m),
                Silver + (silver ?? 0m),
                Revenue + (revenue ?? 0m),
                Grams + (grams ?? 0m)
            );

        public PulseTotalsDto ToDto() =>
            new()
            {
                SaleCount = Count,
                FineValueGoldGrams = FineTotal.Of(Gold),
                FineValueSilverGrams = FineTotal.Of(Silver),
                Revenue = Revenue,
                WeightGrams = Grams,
            };
    }
}
