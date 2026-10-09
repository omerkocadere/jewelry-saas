using System.Globalization;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// Sales analytics for the tenant dashboard: a 24-month trend and month × dimension cross-tabs by
/// purity, category, store and seller, plus the daily grain the operational half of the page runs on.
/// Cached per tenant, invalidated by <see cref="CacheTags.SalesReport"/>.
/// </summary>
/// <param name="StoreId">Optional store filter. Null = all stores.</param>
/// <param name="AsOf">
/// The day to read the report as of: its "today", "this week" and "this month" are that day's, every
/// window ends on it, and nothing sold after it is counted. Null — and any day that has not ended —
/// reads the report as it stands now.
/// </param>
public sealed record GetSalesReportQuery(int? StoreId = null, DateOnly? AsOf = null)
    : IQuery<SalesReportDto>,
        ICacheableQuery,
        ITenantScoped
{
    // Written by hand on purpose: the interface default is GetType().Name, which would serve the
    // all-stores figures to every caller that filtered down to one store — and today's to a caller
    // asking about last Tuesday.
    string ICacheableQuery.CacheKey => $"{nameof(GetSalesReportQuery)}:store:{StoreId}:asOf:{AsOf}";

    // Shorter than the 30-minute default: this is the TenantAdmin's landing page, and a sale the
    // owner just recorded should show up on the next reload rather than half an hour later.
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(15);

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.SalesReport];
}

internal sealed class GetSalesReportQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetSalesReportQuery, SalesReportDto>
{
    /// <summary>
    /// One sale — a goods line of a completed fiş — reduced to the columns every aggregation on this
    /// page reads. One shape, so the measure is read off one place — it is the number the whole report
    /// is denominated in, and two copies of it would be two chances to drift.
    /// </summary>
    /// <remarks>
    /// <b>Init properties, and the call sites must use object-initializer syntax.</b> EF inlines the
    /// caller's <c>Select</c> into the <c>GroupBy</c> that follows, then has to resolve
    /// <c>x.MonthIndex</c> back to the expression it came from. It can do that through a <c>MemberInit</c> and
    /// cannot do it through a constructor call — with positional parameters it bound the group key to
    /// the entire record, arithmetic and all, and the query failed to translate outright. Verified
    /// against SQL Server, not reasoned about.
    ///
    /// <para><see cref="MeasuredSale"/>, <see cref="Measure"/> and <see cref="PeriodCells"/> are
    /// <c>internal</c> rather than <c>private</c> so <c>SalesProjectionTests</c> can read the SQL they
    /// emit.</para>
    /// </remarks>
    internal sealed class MeasuredSale
    {
        public DateTimeOffset SoldAt { get; init; }

        /// <summary>
        /// The UTC calendar month the sale fell in, as whole months since January 1970 —
        /// <see cref="MonthOf"/> turns it back into a year and a month.
        /// </summary>
        /// <remarks>
        /// <para><b>A count from the epoch, never <c>OccurredAt.Month</c>.</b> A fiş's instant is a
        /// <c>DateTimeOffset</c>, and <c>DATEPART</c> — what <c>.Year</c>, <c>.Month</c>, <c>.Day</c> and
        /// <c>.Hour</c> translate to — reads the clock the row was stamped with: half past one in the
        /// morning at +03:00 on the 16th is the 16th to <c>DATEPART</c> and 22:30 on the 15th to every
        /// <c>OccurredAt &gt;= @dayStart</c> beside it. A report that cuts its periods on UTC midnights
        /// and buckets its series on stamped clocks counts one sale on two different days.
        /// <c>DATEDIFF</c> compares instants: it counts the boundaries crossed in UTC, whatever offset
        /// either side carries.</para>
        ///
        /// <para><b>Not <c>AT TIME ZONE 'UTC'</c></b>, the other way to say it: measured on the test
        /// database it cost about five microseconds a call and is wanted three times a row — an
        /// unbounded daily grouping went from under a millisecond of CPU to sixty-three. This costs
        /// nothing measurable, and one integer is a narrower grouping key than three.</para>
        /// </remarks>
        public int MonthIndex { get; init; }

        /// <summary>The UTC calendar day the sale fell on, as whole days since the Unix epoch.</summary>
        /// <remarks><inheritdoc cref="MonthIndex" path="/remarks"/></remarks>
        public int DayIndex { get; init; }

        /// <summary>The UTC hour of the day, 0–23.</summary>
        /// <remarks><inheritdoc cref="MonthIndex" path="/remarks"/></remarks>
        public int Hour { get; init; }

        /// <summary>The line's own karat — <c>null</c> for a fixed-cost piece, and for a coin, whose catalog row carries it.</summary>
        public Karat? Purity { get; init; }

        /// <summary>The shelf piece's category, read off its card — <c>null</c> for a valuable out of the drawer.</summary>
        public int? CategoryId { get; init; }

        /// <summary>The valuable sold — <c>null</c> for a barcoded piece off the shelf.</summary>
        public ValuableKind? Valuable { get; init; }

        /// <summary>Which coin, when <see cref="Valuable"/> is one.</summary>
        public int? GoldCoinId { get; init; }

        public int StoreId { get; init; }
        public int? SellerId { get; init; }
        public string SellerName { get; init; } = string.Empty;

        /// <inheritdoc cref="SoldLine.Pieces"/>
        public int Pieces { get; init; }

        /// <inheritdoc cref="SoldLine.Grams"/>
        public decimal? Grams { get; init; }

        /// <summary>
        /// A barcoded piece off the shelf, rather than a valuable out of the drawer.
        /// </summary>
        /// <remarks>
        /// Carried because stock can only be set beside what left the shelf — see
        /// <c>SalesSeriesDto.ShelfSaleCount</c>. Read off the line, so it needs no card.
        /// </remarks>
        public bool Shelf { get; init; }

        /// <summary>
        /// Has altın the line left the shop at — <c>null</c> for anything that is not a valued line of a
        /// gold fiş.
        /// </summary>
        /// <remarks>
        /// <b>Already at fine-gram precision</b>, unlike <c>ValuedStock.FineGold</c> on the shelf side:
        /// this is a seal read out of a <c>decimal(12,3)</c> column, not a multiplication, so a sum of
        /// these rows is exact and <c>FineTotal.Of</c> rounds nothing. It goes through that call anyway,
        /// so one function owns what a has total looks like on both sides of the dashboard.
        /// </remarks>
        public decimal? FineGold { get; init; }

        /// <summary>Has gümüş the line left the shop at — <c>null</c> off a silver fiş.</summary>
        /// <remarks><inheritdoc cref="FineGold" path="/remarks"/></remarks>
        public decimal? FineSilver { get; init; }

        /// <summary>
        /// A line of a metal fiş that nothing could value, so it is in no has total above.
        /// </summary>
        /// <remarks>
        /// <b>A gap, and only a gap</b> — the sold-side twin of <c>ValuedStock.Incomplete</c>. A
        /// fixed-cost fiş is excluded by its kind: a watch carries no has by its nature and earns money
        /// instead (<c>SaleDocumentItem.Profit</c>). What is left is a line that should have a has and
        /// has none: a card nobody finished, or a coin the catalog no longer carries.
        /// </remarks>
        public bool Unvalued { get; init; }

        /// <summary>
        /// What the line sold for, in the report's currency — <c>null</c> on a fiş written in another.
        /// </summary>
        /// <remarks>
        /// <b>Null rather than nought</b> outside the report's currency, so <c>SUM</c> skips the row
        /// instead of adding dollars to lira; <see cref="OtherCurrency"/> counts those sales, which is
        /// all that can honestly be said of them.
        /// </remarks>
        public decimal? Revenue { get; init; }

        /// <summary>Rung up on a fiş in a currency other than the report's, so it is in no revenue figure.</summary>
        public bool OtherCurrency { get; init; }

        /// <summary>
        /// Days the shelf piece stood before it sold — <c>null</c> for a valuable, which stood on no
        /// shelf.
        /// </summary>
        public int? DaysToSell { get; init; }
    }

    /// <summary>
    /// The one projection every aggregation below composes on: each sale of the given fişler, beside the
    /// has it left the shop at.
    /// </summary>
    /// <remarks>
    /// <para>Which lines are a sale is <see cref="SoldLines"/>' to say, and is said there once for this
    /// report and the list under it.</para>
    ///
    /// <para><b>The line's own seal, per the fiş's register.</b> <c>SaleDocumentItem.FineValue</c> is
    /// what the line counted for in the metal its fiş settles in — a ring's <c>(milyem + işçilik) × net
    /// gram</c>, a çeyrek's has çarpanı — written as the fiş completed, so an edit to a card cannot
    /// restate a closed sale. A fiş is of exactly one kind (<c>SaleKinds</c>), which is what makes the
    /// document's kind the line's register.</para>
    /// </remarks>
    /// <param name="completed">The fişler to read — completed ones, already narrowed to the window and the store.</param>
    /// <param name="cards">Every product card of the tenant, soft-deleted ones included.</param>
    /// <param name="currency">The money <see cref="MeasuredSale.Revenue"/> is summed in — the shop's own.</param>
    internal static IQueryable<MeasuredSale> Measure(
        IQueryable<SaleDocument> completed,
        IQueryable<Product> cards,
        DisplayCurrency currency
    ) =>
        SoldLines
            .Of(completed, cards)
            .Select(x => new MeasuredSale
            {
                SoldAt = x.Fis.OccurredAt,
                MonthIndex = EF.Functions.DateDiffMonth(DateTimeOffset.UnixEpoch, x.Fis.OccurredAt),
                DayIndex = EF.Functions.DateDiffDay(DateTimeOffset.UnixEpoch, x.Fis.OccurredAt),
                Hour = EF.Functions.DateDiffHour(DateTimeOffset.UnixEpoch, x.Fis.OccurredAt) % 24,
                Purity = x.Line.Purity,
                CategoryId = (int?)x.Card!.CategoryId,
                Valuable = x.Line.Kind,
                GoldCoinId = x.Line.GoldCoinId,
                StoreId = x.Fis.StoreId,
                SellerId = x.Fis.SellerId,
                SellerName = x.Fis.SellerFullName,
                Pieces = x.Pieces,
                Grams = x.Grams,
                Shelf = x.Line.ProductId != null,
                FineGold = x.Fis.Kind == SaleKind.Gold ? x.Line.FineValue : null,
                FineSilver = x.Fis.Kind == SaleKind.Silver ? x.Line.FineValue : null,
                Unvalued = x.Fis.Kind != SaleKind.FixedCost && x.Line.FineValue == null,
                Revenue = x.Fis.Currency == currency ? x.Line.LineTotal : (decimal?)null,
                OtherCurrency = x.Fis.Currency != currency,
                // Translates to DATEDIFF(day, …). `(OccurredAt - Created).TotalDays` does not translate
                // at all and would drag every sold row into memory.
                DaysToSell = (int?)EF.Functions.DateDiffDay(x.Card.Created, x.Fis.OccurredAt),
            });

    /// <summary>A <see cref="MeasuredSale.MonthIndex"/> as the year and month it stands for.</summary>
    private static (int Year, int Month) MonthOf(int monthIndex) => (1970 + (monthIndex / 12), (monthIndex % 12) + 1);

    /// <summary>
    /// A sale row narrowed to one dimension's key plus its measures — the shape the seller and store
    /// cross-tabs group on. Named rather than anonymous so <see cref="CrossTabAsync"/> can be written
    /// once instead of once per dimension.
    /// </summary>
    /// <remarks><inheritdoc cref="MeasuredSale" path="/remarks/b"/> Same reason as
    /// <see cref="MeasuredSale"/>.</remarks>
    private sealed class KeyedSale
    {
        /// <inheritdoc cref="MeasuredSale.MonthIndex"/>
        public int MonthIndex { get; init; }
        public int? Id { get; init; }
        public string Label { get; init; } = string.Empty;
        public int Pieces { get; init; }
        public bool Shelf { get; init; }
        public decimal? FineGold { get; init; }
        public decimal? FineSilver { get; init; }
        public int? DaysToSell { get; init; }
    }

    /// <summary>
    /// Month × dimension, aggregated in SQL. The seller and the store differ only in which column
    /// becomes <see cref="KeyedSale.Id"/> and which becomes <see cref="KeyedSale.Label"/>; the grouping
    /// and every aggregate are identical, so they live here rather than being retyped and having to be
    /// kept in step by hand.
    /// </summary>
    private static async Task<List<SalesCrossTabCell>> CrossTabAsync(
        IQueryable<KeyedSale> keyed,
        CancellationToken cancellationToken
    )
    {
        var rows = await keyed
            .GroupBy(x => new
            {
                x.MonthIndex,
                x.Id,
                x.Label,
            })
            .Select(g => new
            {
                g.Key.MonthIndex,
                g.Key.Id,
                g.Key.Label,
                Count = g.Sum(x => x.Pieces),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
                ShelfCount = g.Count(x => x.Shelf),
                ShelfGold = g.Sum(x => x.Shelf ? x.FineGold : null),
                ShelfSilver = g.Sum(x => x.Shelf ? x.FineSilver : null),
                Days = g.Sum(x => x.DaysToSell),
            })
            .ToListAsync(cancellationToken);

        // The month index becomes a year and a month once the rows are in memory: it is a grouping key
        // on the server, and a calendar position only to the window that lays the cells out.
        return
        [
            .. rows.Select(r =>
            {
                var (year, month) = MonthOf(r.MonthIndex);
                return new SalesCrossTabCell(
                    year,
                    month,
                    r.Id,
                    r.Label,
                    r.Count,
                    r.Gold,
                    r.Silver,
                    r.ShelfCount,
                    r.ShelfGold,
                    r.ShelfSilver,
                    r.Days ?? 0
                );
            }),
        ];
    }

    /// <summary>
    /// The period report's one grouping: each (seller × goods × store × purity) cell that traded in the
    /// source, with its totals for today, this week and this month.
    /// </summary>
    /// <remarks>
    /// <para><b>The three periods are conditional sums over one set of rows</b>, so
    /// <paramref name="sales"/> has to open at the earliest of them — <c>SalesCalendar.PulseStartUtc</c>.
    /// Outside its window a row contributes <c>null</c> rather than <c>0m</c>, which SUM skips — the same
    /// sum, and the one spelling that keeps an unvalued sale out of the total instead of reporting it as
    /// a piece given away.</para>
    ///
    /// <para>No label is read here: a category's code, a coin's code and a store's name are
    /// <see cref="SoldCatalogs"/>, which the handler holds already, so this groups on ids alone.</para>
    /// </remarks>
    internal static IQueryable<PeriodCell> PeriodCells(
        IQueryable<MeasuredSale> sales,
        DateTimeOffset dayStart,
        DateTimeOffset weekStart,
        DateTimeOffset monthStart
    ) =>
        sales
            .GroupBy(x => new
            {
                x.SellerId,
                x.SellerName,
                x.CategoryId,
                x.Valuable,
                x.GoldCoinId,
                x.StoreId,
                x.Purity,
            })
            .Select(g => new PeriodCell
            {
                SellerId = g.Key.SellerId,
                SellerName = g.Key.SellerName,
                CategoryId = g.Key.CategoryId,
                Valuable = g.Key.Valuable,
                GoldCoinId = g.Key.GoldCoinId,
                StoreId = g.Key.StoreId,
                Purity = g.Key.Purity,
                LastSoldAt = g.Max(x => x.SoldAt),
                DayCount = g.Sum(x => x.SoldAt >= dayStart ? x.Pieces : 0),
                DayGold = g.Sum(x => x.SoldAt >= dayStart ? x.FineGold : null),
                DaySilver = g.Sum(x => x.SoldAt >= dayStart ? x.FineSilver : null),
                DayRevenue = g.Sum(x => x.SoldAt >= dayStart ? x.Revenue : null),
                DayGrams = g.Sum(x => x.SoldAt >= dayStart ? x.Grams : null),
                WeekCount = g.Sum(x => x.SoldAt >= weekStart ? x.Pieces : 0),
                WeekGold = g.Sum(x => x.SoldAt >= weekStart ? x.FineGold : null),
                WeekSilver = g.Sum(x => x.SoldAt >= weekStart ? x.FineSilver : null),
                WeekRevenue = g.Sum(x => x.SoldAt >= weekStart ? x.Revenue : null),
                WeekGrams = g.Sum(x => x.SoldAt >= weekStart ? x.Grams : null),
                // Conditional like the other two: the source opens at the earliest period, which
                // reaches back into last month whenever this week does.
                MonthCount = g.Sum(x => x.SoldAt >= monthStart ? x.Pieces : 0),
                MonthGold = g.Sum(x => x.SoldAt >= monthStart ? x.FineGold : null),
                MonthSilver = g.Sum(x => x.SoldAt >= monthStart ? x.FineSilver : null),
                MonthRevenue = g.Sum(x => x.SoldAt >= monthStart ? x.Revenue : null),
                MonthGrams = g.Sum(x => x.SoldAt >= monthStart ? x.Grams : null),
            });

    public async Task<Result<SalesReportDto>> Handle(GetSalesReportQuery request, CancellationToken cancellationToken)
    {
        // A day that has ended is read as of it: the calendar and the window are that day's, and the
        // source stops at its last instant. Today — and a day that has not come — is read live: there
        // is no "as of tomorrow", and today is still being written.
        var closedDay = request.AsOf is { } day && day < timeProvider.GetUtcToday() ? day : (DateOnly?)null;

        var now = closedDay?.AtMidnightUtc() ?? timeProvider.GetUtcNow();
        var window = new SalesWindow(now);
        var calendar = new SalesCalendar(now);

        // Captured into locals so they reach SQL as parameters rather than as member accesses on the
        // calendar that EF would have to evaluate on its own.
        var dayStart = calendar.DayStartUtc;
        var weekStart = calendar.WeekStartUtc;
        var monthStart = calendar.MonthStartUtc;
        var pulseStart = calendar.PulseStartUtc;

        // Read per request and carried on the response: the report is cached, and a figure in a currency
        // the shop has since left is dropped with the cache when the currency changes
        // (UpdateTenantCurrencyCommand) rather than outliving it for a quarter of an hour.
        var currency = await dbContext.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        var completed = SoldLines.Completed(dbContext, request.StoreId);

        if (closedDay is { } closed)
        {
            // One upper bound on the source every aggregation below composes on, so none of them can
            // forget it — the headline, the daily series, the records and the lists alike know nothing
            // of what sold after that day.
            var closedAt = closed.AddDays(1).AtMidnightUtc();
            completed = completed.Where(d => d.OccurredAt < closedAt);
        }

        var cards = SoldLines.Cards(dbContext);

        var sales = Measure(completed.Where(d => d.OccurredAt >= window.Start), cards, currency);

        var catalogs = await SoldCatalogs.LoadAsync(dbContext, cancellationToken);
        var categoryCodes = catalogs.CategoryCodes;
        var coins = catalogs.Coins;

        // No store list when a store filter is active — a one-row breakdown of the store the caller
        // already picked is noise. Mirrors GetTenantReportQuery.
        var storeNames = request.StoreId.HasValue ? null : catalogs.StoreNames;

        // ============================================================
        // Twelve months and the twelve before
        // ============================================================

        // Round trips, awaited one after another. Task.WhenAll would be a bug, not an optimisation:
        // IApplicationDbContext is scoped and not thread-safe.
        //
        // The monthly totals stay their own query rather than being summed out of a cross-tab. The
        // headline number has to be exactly right, and deriving it would make it depend on whichever
        // dimension happened to be chosen to derive it from.
        var monthlyRows = await sales
            .GroupBy(x => x.MonthIndex)
            .Select(g => new
            {
                MonthIndex = g.Key,
                Count = g.Sum(x => x.Pieces),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
                Revenue = g.Sum(x => x.Revenue),
                // Counted here rather than in its own query: it is the same grouping the totals are
                // taken over, so the note under the headline covers exactly the months the headline does.
                Unvalued = g.Sum(x => x.Unvalued ? x.Pieces : 0),
                ShelfCount = g.Count(x => x.Shelf),
                Days = g.Sum(x => x.DaysToSell),
            })
            .ToListAsync(cancellationToken);

        // What was sold and at which karat, in one grouping: the two dimensions a coin needs its
        // catalog row for, so both are folded in memory from the same rows — a çeyrek under its own
        // name in one list and under 22 ayar in the other.
        var goodsRows = await sales
            .GroupBy(x => new
            {
                x.MonthIndex,
                x.CategoryId,
                x.Valuable,
                x.GoldCoinId,
                x.Purity,
            })
            .Select(g => new
            {
                g.Key.MonthIndex,
                g.Key.CategoryId,
                g.Key.Valuable,
                g.Key.GoldCoinId,
                g.Key.Purity,
                Count = g.Sum(x => x.Pieces),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
                ShelfCount = g.Count(x => x.Shelf),
                ShelfGold = g.Sum(x => x.Shelf ? x.FineGold : null),
                ShelfSilver = g.Sum(x => x.Shelf ? x.FineSilver : null),
                Days = g.Sum(x => x.DaysToSell),
            })
            .ToListAsync(cancellationToken);

        List<SalesCrossTabCell> categoryCells = [];
        List<SalesCrossTabCell> purityCells = [];

        foreach (var r in goodsRows)
        {
            var (year, month) = MonthOf(r.MonthIndex);
            var purity = (int?)SoldGoods.Purity(r.Purity, r.GoldCoinId, coins);

            categoryCells.Add(
                new SalesCrossTabCell(
                    year,
                    month,
                    r.CategoryId,
                    SoldGoods.Label(r.CategoryId, r.GoldCoinId, categoryCodes, coins),
                    r.Count,
                    r.Gold,
                    r.Silver,
                    r.ShelfCount,
                    r.ShelfGold,
                    r.ShelfSilver,
                    r.Days ?? 0,
                    r.Valuable
                )
            );

            // The karat number *is* the purity label — stamped here rather than in SQL, which has no
            // reason to format it. The client reads it either way (see the dashboard's `purityLabel`);
            // the raw number is what makes both readings possible.
            purityCells.Add(
                new SalesCrossTabCell(
                    year,
                    month,
                    purity,
                    purity?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    r.Count,
                    r.Gold,
                    r.Silver,
                    r.ShelfCount,
                    r.ShelfGold,
                    r.ShelfSilver,
                    r.Days ?? 0
                )
            );
        }

        var sellerCells = await CrossTabAsync(
            sales.Select(x => new KeyedSale
            {
                MonthIndex = x.MonthIndex,
                Id = x.SellerId,
                Label = x.SellerName,
                Pieces = x.Pieces,
                Shelf = x.Shelf,
                FineGold = x.FineGold,
                FineSilver = x.FineSilver,
                DaysToSell = x.DaysToSell,
            }),
            cancellationToken
        );

        // Which of those sellers have since left. DeletedIdsAsync, not ResolveAsync: the label is the
        // fiş's SellerFullName, a snapshot taken at sale time, and replacing it with the account's
        // present name would rewrite history. Only the flag is wanted.
        //
        // Resolved inside the handler so it lands in the cached payload — CachingBehaviour sits
        // between here and the endpoint, and there is no seam after it. The cost is that a
        // just-deleted seller reads unmarked for up to the 15-minute TTL, which is the right trade
        // for an informational icon on a 24-month report.
        var deletedSellerIds = await dbContext.Users.DeletedIdsAsync(sellerCells.Select(c => c.Id), cancellationToken);

        List<SalesSeriesDto> byStore = [];

        if (storeNames is not null)
        {
            var storeCells = await CrossTabAsync(
                sales.Select(x => new KeyedSale
                {
                    MonthIndex = x.MonthIndex,
                    Id = x.StoreId,
                    Label = string.Empty,
                    Pieces = x.Pieces,
                    Shelf = x.Shelf,
                    FineGold = x.FineGold,
                    FineSilver = x.FineSilver,
                    DaysToSell = x.DaysToSell,
                }),
                cancellationToken
            );

            byStore = window.BuildSeries(
                storeCells.Select(c =>
                    c with
                    {
                        Label = c.Id is { } id ? storeNames.GetValueOrDefault(id, string.Empty) : string.Empty,
                    }
                ),
                ordinal: false
            );
        }

        // ============================================================
        // Daily grain
        // ============================================================

        // Unbounded on purpose — this is the only query on the page that reads the whole history, and
        // it is what makes "all-time record" mean all time. It stays affordable because it groups: a
        // decade of daily trading is a few thousand rows out of SQL, and only the last 400 of them
        // reach the wire.
        var dailyRows = await Measure(completed, cards, currency)
            .GroupBy(x => x.DayIndex)
            .Select(g => new
            {
                DayIndex = g.Key,
                Count = g.Sum(x => x.Pieces),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
                Revenue = g.Sum(x => x.Revenue),
                ShelfCount = g.Count(x => x.Shelf),
                ShelfGold = g.Sum(x => x.Shelf ? x.FineGold : null),
                ShelfSilver = g.Sum(x => x.Shelf ? x.FineSilver : null),
                // Beside the sum it explains: the same rows, so the note the screen prints covers
                // exactly the days its revenue figures are read from.
                OtherCurrency = g.Sum(x => x.OtherCurrency ? x.Pieces : 0),
            })
            .ToListAsync(cancellationToken);

        // Seller × goods × store × purity for the three pulse periods, in one grouping and one round
        // trip. Bounded by what traded since `pulseStart` — five weeks at most — and folded along each
        // edge below, so four short lists reach the wire rather than the grid.
        var periodCells = await PeriodCells(
                Measure(completed.Where(d => d.OccurredAt >= pulseStart), cards, currency),
                dayStart,
                weekStart,
                monthStart
            )
            .ToListAsync(cancellationToken);

        var hourRows = await Measure(completed.Where(d => d.OccurredAt >= calendar.HourlyStart), cards, currency)
            .GroupBy(x => x.Hour)
            .Select(g => new
            {
                Hour = g.Key,
                Count = g.Sum(x => x.Pieces),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
            })
            .ToListAsync(cancellationToken);

        List<SalesDayDto> allDays =
        [
            .. dailyRows
                .Select(r => new SalesDayDto
                {
                    Date = ReportWindows.EpochDay.AddDays(r.DayIndex),
                    SaleCount = r.Count,
                    FineValueGoldGrams = FineTotal.Of(r.Gold),
                    FineValueSilverGrams = FineTotal.Of(r.Silver),
                    // Nought, not a gap: a day whose every sale was in another currency summed to NULL.
                    Revenue = r.Revenue ?? 0m,
                    ShelfSaleCount = r.ShelfCount,
                    ShelfFineValueGoldGrams = FineTotal.Of(r.ShelfGold),
                    ShelfFineValueSilverGrams = FineTotal.Of(r.ShelfSilver),
                })
                .OrderBy(d => d.Date),
        ];

        // Over the days that reach the wire, since those are the days a revenue figure can be read from.
        var otherCurrencySales = dailyRows
            .Where(r => ReportWindows.EpochDay.AddDays(r.DayIndex) >= calendar.DailyCutoff)
            .Sum(r => r.OtherCurrency);

        // ============================================================
        // Trend
        // ============================================================

        var monthCounts = new int[SalesWindow.MonthCount];
        var monthGold = new decimal[SalesWindow.MonthCount];
        var monthSilver = new decimal[SalesWindow.MonthCount];
        var monthRevenue = new decimal[SalesWindow.MonthCount];
        var monthUnvalued = new int[SalesWindow.MonthCount];
        var monthShelf = new int[SalesWindow.MonthCount];
        var monthDays = new long[SalesWindow.MonthCount];

        foreach (var row in monthlyRows)
        {
            var (year, month) = MonthOf(row.MonthIndex);

            if (window.TryIndexOf(year, month, out var bucket))
            {
                monthCounts[bucket] = row.Count;
                // Zero rather than null once it lands in the grid: a month whose every sale was
                // unvalued summed to NULL in SQL, and the arrays below are added up, not reported.
                monthGold[bucket] = row.Gold ?? 0m;
                monthSilver[bucket] = row.Silver ?? 0m;
                monthRevenue[bucket] = row.Revenue ?? 0m;
                monthUnvalued[bucket] = row.Unvalued;
                monthShelf[bucket] = row.ShelfCount;
                monthDays[bucket] = row.Days ?? 0;
            }
        }

        List<SalesMonthDto> monthly =
        [
            .. window.Months.Select(
                (m, i) =>
                    new SalesMonthDto
                    {
                        Year = m.Year,
                        Month = m.Month,
                        SaleCount = monthCounts[i],
                        FineValueGoldGrams = FineTotal.Of(monthGold[i]),
                        FineValueSilverGrams = FineTotal.Of(monthSilver[i]),
                        Revenue = monthRevenue[i],
                    }
            ),
        ];

        // Scalar totals cover the displayed window only, so they line up with the series totals that
        // the ranking tables show and the stacked chart draws.
        var displayed = Enumerable.Range(0, SalesWindow.MonthCount).Where(SalesWindow.IsDisplayed).ToList();
        var shelfCount = displayed.Sum(i => monthShelf[i]);
        var totalDays = displayed.Sum(i => monthDays[i]);

        return Result.Success(
            new SalesReportDto
            {
                TotalSaleCount = displayed.Sum(i => monthCounts[i]),
                TotalFineValueGoldGrams = FineTotal.Of(displayed.Sum(i => monthGold[i])),
                TotalFineValueSilverGrams = FineTotal.Of(displayed.Sum(i => monthSilver[i])),
                UnvaluedSaleCount = displayed.Sum(i => monthUnvalued[i]),
                // Over the shelf pieces alone — see SalesReportDto.AverageDaysToSell.
                AverageDaysToSell = shelfCount > 0 ? (double)totalDays / shelfCount : null,
                Currency = currency,
                OtherCurrencySaleCount = otherCurrencySales,
                Monthly = monthly,
                ByPurity = window.BuildSeries(purityCells, ordinal: true),
                ByCategory = window.BuildSeries(categoryCells, ordinal: false),
                ByStore = byStore,
                BySeller = window.BuildSeries(sellerCells, ordinal: false, deletedSellerIds),
                Daily = [.. allDays.Where(d => d.Date >= calendar.DailyCutoff)],
                Records = SalesCalendar.BuildRecords(allDays),
                PeriodBreakdown = PeriodBreakdown.Build(
                    periodCells,
                    categoryCodes,
                    coins,
                    storeNames,
                    deletedSellerIds
                ),
                Hourly =
                [
                    .. hourRows
                        .OrderBy(r => r.Hour)
                        .Select(r => new SalesHourDto
                        {
                            Hour = r.Hour,
                            SaleCount = r.Count,
                            FineValueGoldGrams = FineTotal.Of(r.Gold),
                            FineValueSilverGrams = FineTotal.Of(r.Silver),
                        }),
                ],
                HourlyDays = SalesCalendar.HourlyDays,
                PeriodStarts = calendar.PeriodStarts,
            }
        );
    }
}
