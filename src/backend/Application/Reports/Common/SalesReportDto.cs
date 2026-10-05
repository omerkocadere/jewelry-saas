using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Sales analytics for the tenant dashboard: a 24-month trend plus four month × dimension
/// cross-tabs (purity, category, store, seller).
/// </summary>
/// <remarks>
/// <para><b>A sale is a goods line on a completed fiş</b> — a barcoded piece off the shelf or a valuable
/// out of the drawer: a çeyrek, gram altın, a bar. The lira a hurda alımı hands over is a line too, and
/// is money; a cancelled fiş sold nothing. Every figure here counts exactly those lines, so it counts
/// the fişler the till's own summary and the earnings report count.</para>
///
/// <para><b>Two windows, deliberately.</b> <see cref="Monthly"/> and every
/// <c>SalesSeriesDto.Monthly*</c> array carry <b>24</b> buckets; the UI plots the last 12 and uses
/// the previous 12 for the year-over-year comparison. Jewelry is seasonal — wedding season, Ramadan,
/// New Year — so month-over-month reads as noise; the honest comparison is the same month last year.
/// Every scalar total (here and on each series) covers the <b>last 12 months only</b>, because that
/// is the window the UI ranks and headlines. Keeping one window for the arrays and another for the
/// totals is the point, not an oversight: within the 12-month window the series totals sum back to
/// the totals on this record, which is what makes the stacked chart's column heights add up to the
/// trend line.</para>
/// <para><b>No localized text.</b> The response is cached per tenant, not per language
/// (<c>t:{tenantId}:GetSalesReportQuery</c>), so a server-formatted month or category name would
/// serve the first caller's language to the whole tenant for the next 15 minutes. Months travel as
/// raw <c>{Year, Month}</c> and categories as <c>Category.Code</c>; the client resolves both.</para>
/// </remarks>
public record SalesReportDto
{
    /// <summary>Pieces sold in the last 12 months — a coin by the piece, weighed metal by the line.</summary>
    public int TotalSaleCount { get; init; }

    /// <summary>
    /// Has altın sold in the last 12 months, in grams — <b>what each sale counted its piece at</b>.
    /// </summary>
    /// <remarks>
    /// <para><b>The valuation has, read off a seal and not recomputed.</b> A gram-priced piece counts for
    /// <c>net gram × (milyem + işçilik)</c> and a çeyrek for its has çarpanı, sealed on the fiş line
    /// (<c>SaleDocumentItem.FineValue</c>) the moment it left the shop. So a ring the dashboard counted at
    /// 1,714 g on the shelf is counted at 1,714 g here once it sells, and an edit to its card next month
    /// cannot restate a closed sale.</para>
    ///
    /// <para><b>Sums what is valued, counts what could not be.</b> A sale with no seal behind it lowers no
    /// total instead of pulling one down as though the piece had been given away;
    /// <see cref="UnvaluedSaleCount"/> says how many such sales there are, and is never an addend.</para>
    /// </remarks>
    public decimal TotalFineValueGoldGrams { get; init; }

    /// <summary>Has gümüş sold in the last 12 months, in grams.</summary>
    /// <remarks>
    /// <inheritdoc cref="TotalFineValueGoldGrams" path="/remarks"/>
    /// <para>Its own register, never converted into the gold one: no rate crosses between them.</para>
    /// </remarks>
    public decimal TotalFineValueSilverGrams { get; init; }

    /// <summary>
    /// Metal pieces sold in the last 12 months that nothing sealed a has for, so they are in no total on
    /// this response.
    /// </summary>
    /// <remarks>
    /// <para><b>A gap stated, never a zero summed</b> — the sold-side twin of
    /// <c>TenantReportDto.TotalIncompleteProducts</c>, and like it never an addend. What lands here is a
    /// line on a metal fiş that nothing could value: a card nobody finished — a missing purity, weight or
    /// işçilik — or a coin the catalog no longer carries. A watch is not one — it sells on a fixed-cost
    /// fiş, carries no has by its nature and earns money instead.</para>
    ///
    /// <para><b>The twelve-month window only</b>, matching every scalar total here. The all-time
    /// <see cref="Records"/> and the unbounded <see cref="Daily"/> series reach further back, where
    /// unsealed sales are commoner, and understate to exactly that extent.</para>
    /// </remarks>
    public int UnvaluedSaleCount { get; init; }

    /// <summary>
    /// Mean shelf life in days (sale date − creation date) of the shelf pieces sold in the last 12 months.
    /// Null when none sold in that window.
    /// </summary>
    /// <remarks>A valuable out of the drawer stood on no shelf, and is in neither half of the division.</remarks>
    public double? AverageDaysToSell { get; init; }

    /// <summary>
    /// The money every <c>Revenue</c> on this response is in: the shop's own currency, as it stood when the
    /// report was built.
    /// </summary>
    /// <remarks>
    /// <para><b>What the pieces sold for</b> — each fiş line's own total, so it counts exactly the sales
    /// the piece count and the has beside it count.</para>
    ///
    /// <para><b>One currency, never a sum across two.</b> A fiş is written in the shop's currency of the day,
    /// and a customer's dollars are a tender on it, already in that money — so in a shop that never changed
    /// its currency every sale is here. Sales rung up while it priced in another are in every count and has
    /// figure and in no revenue: <see cref="OtherCurrencySaleCount"/> says how many.</para>
    /// </remarks>
    public DisplayCurrency Currency { get; init; }

    /// <summary>
    /// Sales in <see cref="Daily"/>'s window rung up in a currency other than <see cref="Currency"/>.
    /// </summary>
    /// <remarks>Stated, never converted: no rate on a fiş line says what those dollars were in lira.</remarks>
    public int OtherCurrencySaleCount { get; init; }

    /// <summary>
    /// Exactly 24 buckets, oldest first, zero-filled. Every <c>SalesSeriesDto.Monthly*</c> array is
    /// index-aligned with this list.
    /// </summary>
    public List<SalesMonthDto> Monthly { get; init; } = [];

    /// <summary>
    /// By karat/ayar, ascending (8K … 24K, then 800 … 999). Includes a no-purity bucket
    /// (<c>Id = null</c>) for FixedCost sales, so the series still sum to
    /// <see cref="TotalSaleCount"/>. A coin is listed under its catalog hallmark.
    /// </summary>
    public List<SalesSeriesDto> ByPurity { get; init; } = [];

    /// <summary>
    /// By what was sold, best-selling first: a shelf piece under its category, a valuable out of the
    /// drawer under itself (<see cref="SalesSeriesDto.Valuable"/>).
    /// </summary>
    public List<SalesSeriesDto> ByCategory { get; init; } = [];

    /// <summary>By store, best-selling first. Empty when the request filtered to a single store —
    /// a one-row breakdown of the store you already picked says nothing.</summary>
    public List<SalesSeriesDto> ByStore { get; init; } = [];

    /// <summary>By seller, best-selling first.</summary>
    public List<SalesSeriesDto> BySeller { get; init; } = [];

    // ============================================================
    // Daily grain — the operational half
    // ============================================================

    /// <summary>
    /// The recent past, oldest first, <b>sparse</b> — only days that sold something. The client
    /// spreads them onto a dense axis and zero-fills the gaps.
    /// </summary>
    /// <remarks>
    /// This one list answers every daily and weekly question on the dashboard: the pulse cards and
    /// their period-over-period deltas, the sparklines, the weekly trend, and the 364-day calendar.
    /// It is one <c>GROUP BY</c> and it replaces the six separate queries those features would
    /// otherwise have needed — which is also why the trend chart's weekly view issues no request.
    /// </remarks>
    public List<SalesDayDto> Daily { get; init; } = [];

    /// <summary>All-time bests per metric — see <see cref="SalesRecordsDto"/>.</summary>
    public SalesRecordsDto Records { get; init; } = new();

    /// <summary>Today, this week and this month by category, purity, seller and store.</summary>
    public SalesPeriodBreakdownDto PeriodBreakdown { get; init; } = new();

    /// <summary>
    /// Sales by hour of day, <b>UTC</b>. Up to 24 rows, sparse. The client shifts to local — see
    /// <see cref="SalesHourDto.Hour"/>.
    /// </summary>
    public List<SalesHourDto> Hourly { get; init; } = [];

    /// <summary>The window <see cref="Hourly"/> was measured over, in days.</summary>
    /// <remarks>
    /// On the wire for the same reason as <see cref="TenantReportDto.RecentSalesDays"/>: the card
    /// says "over the last 90 days" in three languages, and a number held as a constant on each side
    /// drifts silently the day one of them changes. Nothing fails — the label is simply a lie.
    /// </remarks>
    public int HourlyDays { get; init; }

    /// <summary>The boundaries <see cref="PeriodBreakdown"/> was cut on, so the client cuts <see cref="Daily"/> the same way.</summary>
    public SalesPeriodStartsDto PeriodStarts { get; init; } = new();
}

/// <summary>One month of sales. Raw year/month — see the localization note on <see cref="SalesReportDto"/>.</summary>
public record SalesMonthDto
{
    public int Year { get; init; }

    /// <summary>1-12.</summary>
    public int Month { get; init; }

    public int SaleCount { get; init; }

    /// <inheritdoc cref="SalesReportDto.TotalFineValueGoldGrams"/>
    public decimal FineValueGoldGrams { get; init; }

    /// <inheritdoc cref="SalesReportDto.TotalFineValueSilverGrams"/>
    public decimal FineValueSilverGrams { get; init; }

    /// <inheritdoc cref="SalesReportDto.Currency" path="/remarks"/>
    public decimal Revenue { get; init; }
}

/// <summary>
/// One row of a month × dimension cross-tab. The same shape carries all four dimensions, so the
/// chart mapper and the ranking table are written once and reused four times.
/// </summary>
public record SalesSeriesDto
{
    /// <summary>
    /// Purity value, CategoryId, StoreId or UserId. <c>null</c> in <see cref="SalesReportDto.ByPurity"/>
    /// for a FixedCost sale that has no purity at all, and in <see cref="SalesReportDto.ByCategory"/>
    /// for a valuable, which has no category. A deleted seller keeps their ID: users are soft-deleted,
    /// so the <c>ON DELETE SET NULL</c> on the FK never fires.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// The valuable this row stands for — a coin, gram altın, a bar, hurda. Only ever set on
    /// <see cref="SalesReportDto.ByCategory"/>, on the rows that are not a category; a coin's own code is
    /// its <see cref="Label"/>.
    /// </summary>
    public ValuableKind? Valuable { get; init; }

    /// <summary>
    /// The user behind this row has been deleted. Only ever true on
    /// <see cref="SalesReportDto.BySeller"/> — the other three dimensions have no user behind them.
    /// <see cref="Label"/> still carries the seller's name as snapshotted at sale time; this flag
    /// only tells the client to mark it.
    /// </summary>
    public bool IsDeleted { get; init; }

    /// <summary>
    /// The only label the server can supply without knowing the caller's language: a store name, the
    /// seller's name as snapshotted at sale time, a category or coin <b>code</b>, or the purity number.
    /// Empty on the no-purity bucket, a valuable that is not a coin and a sale recorded by a user with no
    /// name — the client names all three.
    /// </summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Pieces sold in the last 12 months — every goods line, shelf piece or valuable.</summary>
    public int TotalSaleCount { get; init; }

    /// <summary>Has altın sold in the last 12 months, in grams.</summary>
    /// <remarks><inheritdoc cref="SalesReportDto.TotalFineValueGoldGrams" path="/remarks"/></remarks>
    public decimal TotalFineValueGoldGrams { get; init; }

    /// <summary>Has gümüş sold in the last 12 months, in grams.</summary>
    /// <remarks><inheritdoc cref="SalesReportDto.TotalFineValueGoldGrams" path="/remarks"/></remarks>
    public decimal TotalFineValueSilverGrams { get; init; }

    /// <summary>
    /// The part of <see cref="TotalSaleCount"/> that came off the shelf: barcoded pieces.
    /// </summary>
    /// <remarks>
    /// <b>What stock is set beside, and only this.</b> A row's share of sales is read against its share of
    /// the case to say whether the shop holds too much or too little of it — and the case holds barcoded
    /// pieces. A hundred çeyrek sold out of the drawer are sales and are in every total above; counted
    /// into that comparison they would make every category read as overstocked.
    /// </remarks>
    public int ShelfSaleCount { get; init; }

    /// <summary>The part of <see cref="TotalFineValueGoldGrams"/> the shelf pieces carried.</summary>
    /// <remarks><inheritdoc cref="ShelfSaleCount" path="/remarks"/></remarks>
    public decimal ShelfFineValueGoldGrams { get; init; }

    /// <summary>The part of <see cref="TotalFineValueSilverGrams"/> the shelf pieces carried.</summary>
    /// <remarks><inheritdoc cref="ShelfSaleCount" path="/remarks"/></remarks>
    public decimal ShelfFineValueSilverGrams { get; init; }

    /// <summary>
    /// Mean shelf life in days of the shelf pieces sold in the last 12 months. Null when this row sold
    /// none then.
    /// </summary>
    public double? AverageDaysToSell { get; init; }

    /// <summary>24 elements, index-aligned with <see cref="SalesReportDto.Monthly"/>.</summary>
    public List<int> MonthlySaleCounts { get; init; } = [];

    /// <inheritdoc cref="MonthlySaleCounts"/>
    public List<decimal> MonthlyFineValueGoldGrams { get; init; } = [];

    /// <inheritdoc cref="MonthlySaleCounts"/>
    public List<decimal> MonthlyFineValueSilverGrams { get; init; } = [];
}
