namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// One day of sales. <see cref="Date"/> is a UTC calendar date, serialized as <c>"2026-08-13"</c>.
/// </summary>
/// <remarks>
/// <b>The daily series is sparse.</b> Only days that sold something are on the wire; the client
/// spreads them onto a dense axis. A shop with three months of history and 59 trading days sends 59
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
}

/// <summary>
/// Sales in one hour of the day, aggregated across the recent window — the shop's daily rhythm.
/// </summary>
/// <remarks>
/// <b><see cref="Hour"/> is UTC, and stays UTC.</b> The client shifts it to the reader's zone. Doing
/// it here would need a timezone the tenant does not have, and would contradict the UTC-bucketing
/// decision the monthly window already documents. The browser is the only party that knows its own
/// offset, and unlike the daily buckets — where the shop's opening hours keep UTC and local days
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

/// <summary>One metric's three records. Each is null until the shop has traded at all.</summary>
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

/// <summary>Sales totals for one leader row over one period.</summary>
public record PulseTotalsDto
{
    public int SaleCount { get; init; }
    public decimal FineValueGoldGrams { get; init; }
    public decimal FineValueSilverGrams { get; init; }
}

/// <summary>
/// One (seller × category) pair with its totals for each of the three pulse periods. The client
/// sums along whichever axis the card needs — by seller for "who sold most", by category for "what
/// sold most" — so one small response answers six questions.
/// </summary>
/// <remarks>
/// Bounded by the number of distinct pairs that actually traded this month, not by the calendar:
/// six sellers across ten categories is sixty rows at worst. That is why this is a cross-product
/// rather than a day-grain grid — the grid would have carried one row per day per pair.
/// </remarks>
public record PulseLeaderRowDto
{
    /// <summary>Null for a sale recorded before seller metadata existed.</summary>
    public int? SellerId { get; init; }

    /// <summary>The seller's name as snapshotted at sale time. Empty when the account had no name.</summary>
    public string SellerName { get; init; } = string.Empty;

    public int CategoryId { get; init; }

    public PulseTotalsDto Day { get; init; } = new();
    public PulseTotalsDto Week { get; init; } = new();
    public PulseTotalsDto Month { get; init; } = new();
}

/// <summary>
/// The UTC dates the three pulse periods open on — today, this week's Monday, this month's first.
/// </summary>
/// <remarks>
/// <b>On the wire so the two halves cannot drift.</b> The client slices the daily series to get
/// "sold today" and reads <see cref="SalesReportDto.Leaders"/> to get "today's top seller". If each
/// side decided where today starts, a reader near midnight — or anyone whose clock disagrees with
/// the server's — could see a leader who sold more than the total. Same reasoning as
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
/// <para><b>Nominal metal, and no longer the same substance as the series it is plotted against.</b>
/// <see cref="SalesDayDto"/> now carries what a fiş sealed each sold piece at, işçilik in;
/// <see cref="PureGoldGrams"/> here is still <c>net gram × milyem</c>. The intake side has no seal to
/// read — nothing has valued a piece the shop has only just taken in — so the two cannot be made equal by
/// reading a column, and counting labour into the intake side too is a decision about the chart rather
/// than a rename. Until it is taken, the stock-flow chart's two bars differ by roughly the shop's labour
/// rate on whatever it sold. Written on <c>TenantReportDto.DailyAdded</c> and on
/// <c>GetTenantReportQueryHandler.PureGrams</c> as well.</para>
/// </remarks>
public record InventoryDayDto
{
    public DateOnly Date { get; init; }
    public int ProductCount { get; init; }

    /// <summary>Fine gold taken in, in grams at nominal fineness — <c>net gram × milyem</c>.</summary>
    public decimal PureGoldGrams { get; init; }

    /// <inheritdoc cref="PureGoldGrams"/>
    public decimal PureSilverGrams { get; init; }
}
