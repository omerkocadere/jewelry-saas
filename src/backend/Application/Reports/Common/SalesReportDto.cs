namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Sales analytics for the tenant dashboard: a 24-month trend plus four month × dimension
/// cross-tabs (purity, category, store, seller).
/// </summary>
/// <remarks>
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
    /// <summary>Units sold in the last 12 months.</summary>
    public int TotalSaleCount { get; init; }

    /// <summary>Pure gold sold in the last 12 months, in grams (NetWeight × fineness).</summary>
    public decimal TotalPureGoldGrams { get; init; }

    /// <summary>Pure silver sold in the last 12 months, in grams.</summary>
    public decimal TotalPureSilverGrams { get; init; }

    /// <summary>
    /// Mean shelf life in days (sale date − creation date) over the last 12 months.
    /// Null when nothing sold in that window.
    /// </summary>
    public double? AverageDaysToSell { get; init; }

    /// <summary>
    /// Exactly 24 buckets, oldest first, zero-filled. Every <c>SalesSeriesDto.Monthly*</c> array is
    /// index-aligned with this list.
    /// </summary>
    public List<SalesMonthDto> Monthly { get; init; } = [];

    /// <summary>
    /// By karat/ayar, ascending (8K … 24K, then 800 … 999). Includes a no-purity bucket
    /// (<c>Id = null</c>) for FixedCost sales, so the series still sum to
    /// <see cref="TotalSaleCount"/>.
    /// </summary>
    public List<SalesSeriesDto> ByPurity { get; init; } = [];

    /// <summary>By category, best-selling first.</summary>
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
    /// their period-over-period deltas, the sparklines, the weekly trend, and the 365-day calendar.
    /// It is one <c>GROUP BY</c> and it replaces the six separate queries those features would
    /// otherwise have needed — which is also why the trend chart's weekly view issues no request.
    /// </remarks>
    public List<SalesDayDto> Daily { get; init; } = [];

    /// <summary>All-time bests per metric — see <see cref="SalesRecordsDto"/>.</summary>
    public SalesRecordsDto Records { get; init; } = new();

    /// <summary>Seller × category totals for today, this week and this month.</summary>
    public List<PulseLeaderRowDto> Leaders { get; init; } = [];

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

    /// <summary>The boundaries <see cref="Leaders"/> was cut on, so the client cuts <see cref="Daily"/> the same way.</summary>
    public SalesPeriodStartsDto PeriodStarts { get; init; } = new();
}

/// <summary>One month of sales. Raw year/month — see the localization note on <see cref="SalesReportDto"/>.</summary>
public record SalesMonthDto
{
    public int Year { get; init; }

    /// <summary>1-12.</summary>
    public int Month { get; init; }

    public int SaleCount { get; init; }
    public decimal PureGoldGrams { get; init; }
    public decimal PureSilverGrams { get; init; }
}

/// <summary>
/// One row of a month × dimension cross-tab. The same shape carries all four dimensions, so the
/// chart mapper and the ranking table are written once and reused four times.
/// </summary>
public record SalesSeriesDto
{
    /// <summary>
    /// Purity value, CategoryId, StoreId or UserId. <c>null</c> in <see cref="SalesReportDto.ByPurity"/>
    /// for a FixedCost sale that has no purity at all, and for a sale predating sale metadata. A
    /// deleted seller keeps their ID: users are soft-deleted, so the <c>ON DELETE SET NULL</c> on the
    /// FK never fires.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// The user behind this row has been deleted. Only ever true on
    /// <see cref="SalesReportDto.BySeller"/> — the other three dimensions have no user behind them.
    /// <see cref="Label"/> still carries the seller's name as snapshotted at sale time; this flag
    /// only tells the client to mark it.
    /// </summary>
    public bool IsDeleted { get; init; }

    /// <summary>
    /// The only label the server can supply without knowing the caller's language: a store name, the
    /// seller's name as snapshotted at sale time, a category <b>code</b>, or the purity number. Empty
    /// on the no-purity bucket and a sale recorded by a user with no name — the client names both.
    /// </summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Units sold in the last 12 months.</summary>
    public int TotalSaleCount { get; init; }

    /// <summary>Pure gold sold in the last 12 months, in grams.</summary>
    public decimal TotalPureGoldGrams { get; init; }

    /// <summary>Pure silver sold in the last 12 months, in grams.</summary>
    public decimal TotalPureSilverGrams { get; init; }

    /// <summary>Mean shelf life in days over the last 12 months. Null when this row sold nothing then.</summary>
    public double? AverageDaysToSell { get; init; }

    /// <summary>24 elements, index-aligned with <see cref="SalesReportDto.Monthly"/>.</summary>
    public List<int> MonthlySaleCounts { get; init; } = [];

    /// <inheritdoc cref="MonthlySaleCounts"/>
    public List<decimal> MonthlyPureGoldGrams { get; init; } = [];

    /// <inheritdoc cref="MonthlySaleCounts"/>
    public List<decimal> MonthlyPureSilverGrams { get; init; } = [];
}
