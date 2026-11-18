using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// One day of sales. <see cref="Date"/> is a UTC calendar date, serialized as <c>"2026-08-13"</c>.
/// </summary>
/// <remarks>
/// <b>The daily series is sparse.</b> Only days that sold something are on the wire; the client
/// spreads them onto a dense axis. A tenant with three months of history and 59 trading days sends 59
/// rows, not 400 — and a day with no sales carries no information a zero does not.
/// </remarks>
public record SalesDayDto
{
    public DateOnly Date { get; init; }
    public int SaleCount { get; init; }

    /// <inheritdoc cref="SalesReportDto.TotalFineValueGoldGrams"/>
    /// <remarks>
    /// <b>The whole history, so further back than the twelve months
    /// <see cref="SalesReportDto.UnvaluedSaleCount"/> covers.</b> The older the day, the likelier it is
    /// that nothing sealed a has for what sold on it, and this series reports that day as quieter than
    /// it was rather than as unvalued.
    /// </remarks>
    public decimal FineValueGoldGrams { get; init; }

    /// <inheritdoc cref="FineValueGoldGrams"/>
    public decimal FineValueSilverGrams { get; init; }

    /// <inheritdoc cref="SalesReportDto.Currency" path="/remarks"/>
    public decimal Revenue { get; init; }

    /// <summary>The part of <see cref="SaleCount"/> that came off the shelf: barcoded pieces.</summary>
    /// <remarks>
    /// What the stock-flow chart draws against the day's intake. Intake is barcoded pieces coming on to
    /// the shelf, so only what left the shelf can be set beside it — a çeyrek sold out of the drawer never
    /// came in as stock, and counted there it would read as the shelf emptying.
    /// </remarks>
    public int ShelfSaleCount { get; init; }

    /// <summary>The part of <see cref="FineValueGoldGrams"/> the shelf pieces carried.</summary>
    /// <remarks><inheritdoc cref="ShelfSaleCount" path="/remarks"/></remarks>
    public decimal ShelfFineValueGoldGrams { get; init; }

    /// <summary>The part of <see cref="FineValueSilverGrams"/> the shelf pieces carried.</summary>
    /// <remarks><inheritdoc cref="ShelfSaleCount" path="/remarks"/></remarks>
    public decimal ShelfFineValueSilverGrams { get; init; }

    /// <summary>
    /// The day's sales rung up in a currency other than <see cref="SalesReportDto.Currency"/>: in
    /// <see cref="SaleCount"/> and the has figures, and not in <see cref="Revenue"/>.
    /// </summary>
    /// <remarks>
    /// Per day so a screen can say how many sales its own revenue figures leave out — summed over the days
    /// it shows, not over the whole series. Stated, never converted: no rate on a fiş line says what those
    /// dollars were in lira.
    /// </remarks>
    public int OtherCurrencySaleCount { get; init; }
}

/// <summary>
/// Sales in one hour of the day, aggregated across the recent window — the tenant's daily rhythm.
/// </summary>
/// <remarks>
/// <b><see cref="Hour"/> is UTC, and stays UTC.</b> The client shifts it to the reader's zone. Doing
/// it here would need a timezone the tenant does not have, and would contradict the UTC-bucketing
/// decision the monthly window already documents. The browser is the only party that knows its own
/// offset, and unlike the daily buckets — where the tenant's opening hours keep UTC and local days
/// aligned — here the hour <i>is</i> the information, so it has to be shifted somewhere.
/// </remarks>
public record SalesHourDto
{
    /// <summary>0-23, UTC.</summary>
    public int Hour { get; init; }

    public int SaleCount { get; init; }
    public decimal FineValueGoldGrams { get; init; }
    public decimal FineValueSilverGrams { get; init; }
}

/// <summary>The best single day, week or month on record, in one metric.</summary>
public record SalesRecordDto
{
    /// <summary>Inclusive first day of the record period: the day itself, its ISO week's Monday, or the first of its month.</summary>
    public DateOnly Start { get; init; }

    public int SaleCount { get; init; }
    public decimal FineValueGoldGrams { get; init; }
    public decimal FineValueSilverGrams { get; init; }
}

/// <summary>One metric's three records. Each is null until the tenant has traded at all.</summary>
public record SalesRecordSetDto
{
    public SalesRecordDto? Day { get; init; }
    public SalesRecordDto? Week { get; init; }
    public SalesRecordDto? Month { get; init; }
}

/// <summary>
/// All-time bests, one set per metric.
/// </summary>
/// <remarks>
/// <b>Why the server computes these and the client does not.</b> The daily series on the wire is
/// capped at <see cref="ReportWindows.DailyDays"/> days so the payload cannot grow without bound,
/// but "all-time" means all of it. The handler already holds every day in memory to build that
/// slice, so the records cost one pass over a list it has anyway — no second query, no second window.
///
/// <para>One set per metric because they genuinely differ: the day that moved the most pieces is
/// rarely the day that moved the most gold. Picking one and labelling it "best" would be wrong for
/// two of the three selectors the dashboard offers.</para>
/// </remarks>
public record SalesRecordsDto
{
    public SalesRecordSetDto ByCount { get; init; } = new();
    public SalesRecordSetDto ByGold { get; init; } = new();
    public SalesRecordSetDto BySilver { get; init; } = new();
}

/// <summary>Sales totals for one breakdown row over one period.</summary>
public record PulseTotalsDto
{
    public int SaleCount { get; init; }
    public decimal FineValueGoldGrams { get; init; }
    public decimal FineValueSilverGrams { get; init; }

    /// <inheritdoc cref="SalesReportDto.Currency" path="/remarks"/>
    public decimal Revenue { get; init; }

    /// <summary>
    /// What the pieces weighed on the scale, in grams — a shelf piece's net weight, a bar's or hurda's
    /// grams; a coin and a watch add nothing.
    /// </summary>
    /// <remarks>
    /// Not a has, and not comparable across purities: only a list of one purity can honestly say it. The
    /// client prints it on the purity list and nowhere else.
    /// </remarks>
    public decimal WeightGrams { get; init; }
}

/// <summary>
/// One value of one dimension — a category or a valuable, a purity, a seller or a store — with what it
/// sold today, this week and this month.
/// </summary>
/// <remarks>
/// The same identity members as <see cref="SalesSeriesDto"/>, so the client names a row of either the
/// same way; only the measures differ — three period totals here, twenty-four months there.
/// </remarks>
public record PeriodBreakdownRowDto
{
    /// <inheritdoc cref="SalesSeriesDto.Id"/>
    public int? Id { get; init; }

    /// <inheritdoc cref="SalesSeriesDto.IsDeleted"/>
    public bool IsDeleted { get; init; }

    /// <inheritdoc cref="SalesSeriesDto.Valuable"/>
    public ValuableKind? Valuable { get; init; }

    /// <inheritdoc cref="SalesSeriesDto.Label"/>
    public string Label { get; init; } = string.Empty;

    public PulseTotalsDto Day { get; init; } = new();
    public PulseTotalsDto Week { get; init; } = new();
    public PulseTotalsDto Month { get; init; } = new();
}

/// <summary>
/// What sold in the three pulse periods, cut four ways — the period report under the dashboard's
/// day/week/month selector.
/// </summary>
/// <remarks>
/// <para><b>Four short lists rather than one cross-product.</b> The query groups on all four keys at
/// once, and that grid is bounded only by what the tenant sold in five weeks; folded along each edge it is
/// a dozen rows a list. The client ranks them — which row leads depends on the period and the metric
/// the reader has selected, and neither is known here.</para>
///
/// <para>Every list holds the same sales, so each sums to the same total for a period: the one the
/// client reads off <see cref="SalesReportDto.Daily"/> between the boundaries in
/// <see cref="SalesPeriodStartsDto"/>.</para>
/// </remarks>
public record SalesPeriodBreakdownDto
{
    /// <summary>By what was sold: a shelf piece under its category, a valuable under itself.</summary>
    public List<PeriodBreakdownRowDto> ByCategory { get; init; } = [];

    /// <summary>Ascending by karat/ayar, with the no-purity bucket (<c>Id = null</c>) last.</summary>
    public List<PeriodBreakdownRowDto> ByPurity { get; init; } = [];

    public List<PeriodBreakdownRowDto> BySeller { get; init; } = [];

    /// <summary>Empty when the request filtered to a single store — see <see cref="SalesReportDto.ByStore"/>.</summary>
    public List<PeriodBreakdownRowDto> ByStore { get; init; } = [];
}

/// <summary>
/// The UTC dates the three pulse periods open on — today, this week's Monday, this month's first.
/// </summary>
/// <remarks>
/// <b>On the wire so the two halves cannot drift.</b> The client slices the daily series to get
/// "sold today" and reads <see cref="SalesReportDto.PeriodBreakdown"/> to get what today's sales were
/// made of. If each side decided where today starts, a reader near midnight — or anyone whose clock
/// disagrees with the server's — could see a category that sold more than the total. Same reasoning as
/// <see cref="TenantReportDto.RecentSalesDays"/>: a window needs both halves measured against one
/// boundary, and the boundary travels with the data.
/// </remarks>
public record SalesPeriodStartsDto
{
    public DateOnly Day { get; init; }

    /// <summary>Monday of the current ISO week.</summary>
    public DateOnly Week { get; init; }

    public DateOnly Month { get; init; }
}

/// <summary>One day's stock intake — the inventory-side mirror of <see cref="SalesDayDto"/>.</summary>
/// <remarks>
/// <para>Sparse, for the same reason.</para>
///
/// <para><b>The same substance as the series it is drawn against, which is the whole point of the
/// chart.</b> The client plots this opposite <see cref="SalesDayDto"/>'s shelf figures as "what came in
/// against what went out": the sold side is what each fiş sealed its pieces at and this side is what <c>StockValuation</c>
/// says the day's intake counts for — both <c>net gram × (milyem + işçilik)</c>. Measured in nominal metal
/// here instead, a tenant that took in exactly what it sold would read as emptying out by its own labour
/// bill every week, on the chart whose whole job is to answer whether it is.</para>
///
/// <para><b>Read off the cards rather than off a seal, and it has to be</b> — nothing has valued a piece
/// the tenant has only just taken in. So this side moves if a card is edited, where the sold side cannot;
/// that asymmetry is the price of having a figure for intake at all, and it is the intake half of the
/// same figure the case is counted in.</para>
/// </remarks>
public record InventoryDayDto
{
    public DateOnly Date { get; init; }
    public int ProductCount { get; init; }

    /// <summary>
    /// Has altın taken in that day: each piece's <c>net gram × (milyem + işçilik)</c>, summed.
    /// </summary>
    /// <remarks>
    /// A card missing a field contributes nothing rather than a nought — <c>SUM</c> skips it — so a day
    /// whose intake nobody finished reads quieter than it was. How many such cards the tenant has is
    /// <see cref="TenantReportDto.TotalIncompleteProducts"/>, over active stock; this series is not
    /// counted there because it spans every state.
    /// </remarks>
    public decimal FineCostGoldGrams { get; init; }

    /// <inheritdoc cref="FineCostGoldGrams"/>
    public decimal FineCostSilverGrams { get; init; }
}
