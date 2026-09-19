using System.Globalization;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// Sales analytics for the tenant dashboard: a 24-month trend and month × dimension cross-tabs by
/// purity, category, store and seller, plus the daily grain the operational half of the page runs on.
/// Cached per tenant, invalidated by <see cref="CacheTags.SalesReport"/>.
/// </summary>
/// <param name="StoreId">Optional store filter. Null = all stores.</param>
public sealed record GetSalesReportQuery(int? StoreId = null) : IQuery<SalesReportDto>, ICacheableQuery, ITenantScoped
{
    // Written by hand on purpose: the interface default is GetType().Name, which would serve the
    // all-stores figures to every caller that filtered down to one store.
    string ICacheableQuery.CacheKey =>
        StoreId.HasValue ? $"{nameof(GetSalesReportQuery)}:store:{StoreId}" : nameof(GetSalesReportQuery);

    // Shorter than the 30-minute default: this is the TenantAdmin's landing page, and a sale the
    // owner just recorded should show up on the next reload rather than half an hour later.
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(15);

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.SalesReport];
}

internal sealed class GetSalesReportQueryHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : IQueryHandler<GetSalesReportQuery, SalesReportDto>
{
    /// <summary>
    /// A sold product reduced to the columns every aggregation on this page reads, with the has it
    /// left the shop at already resolved. One shape, so the measure is read off one place — it is the
    /// number the whole report is denominated in, and two copies of it would be two chances to drift.
    /// </summary>
    /// <remarks>
    /// <b>Init properties, and the call sites must use object-initializer syntax.</b> EF inlines the
    /// caller's <c>Select</c> into the <c>GroupBy</c> that follows, then has to resolve
    /// <c>x.Year</c> back to the column it came from. It can do that through a <c>MemberInit</c> and
    /// cannot do it through a constructor call — with positional parameters it bound the group key to
    /// the entire record, arithmetic and all, and the query failed to translate outright. Verified
    /// against SQL Server, not reasoned about.
    ///
    /// <para>Members an aggregation never reads are pruned by EF before SQL is emitted, so the daily
    /// and hourly queries pay for neither the category/store joins nor the <c>DATEDIFF</c>.
    /// <b>Measured, not assumed</b> — <c>SalesProjectionTests</c> reads the emitted SQL for the daily
    /// grain and asserts no category or store join, no <c>DATEDIFF</c>, and the sealed has still
    /// summed. Pinned rather than trusted because pruning is a query-pipeline behaviour and not a
    /// language guarantee: an EF upgrade could drop it silently, and the daily query is the one
    /// unbounded read on this page — two joins it does not need would ride across a tenant's entire
    /// sold history, on exactly the query the covering index exists for. <see cref="MeasuredSale"/>
    /// and <see cref="Measure"/> are <c>internal</c> rather than <c>private</c> so that test can
    /// reach them.</para>
    /// </remarks>
    internal sealed class MeasuredSale
    {
        public DateTimeOffset SoldAt { get; init; }
        public int Year { get; init; }
        public int Month { get; init; }
        public int Day { get; init; }
        public int Hour { get; init; }
        public Karat? Purity { get; init; }
        public int CategoryId { get; init; }
        public string CategoryCode { get; init; } = string.Empty;
        public int StoreId { get; init; }
        public string StoreName { get; init; } = string.Empty;
        public int? SoldByUserId { get; init; }
        public string SellerName { get; init; } = string.Empty;

        /// <summary>
        /// Has altın the piece left the shop at — <c>null</c> for anything that is not a valued gold
        /// sale.
        /// </summary>
        /// <remarks>
        /// <b>Already at fine-gram precision</b>, unlike <c>ValuedStock.FineGold</c> on the shelf side:
        /// this is a seal read out of a <c>decimal(12,3)</c> column, not a multiplication, so a sum of
        /// these rows is exact and <c>FineTotal.Of</c> rounds nothing. It goes through that call anyway,
        /// so one function owns what a has total looks like on both sides of the dashboard.
        /// </remarks>
        public decimal? FineGold { get; init; }

        /// <inheritdoc cref="FineGold"/>
        public decimal? FineSilver { get; init; }

        /// <summary>
        /// A metal piece was sold and <b>neither</b> seal could value it, so it is in no total above.
        /// </summary>
        /// <remarks>
        /// <b>A gap, and only a gap</b> — the sold-side twin of <c>ValuedStock.Incomplete</c>. A
        /// fixed-cost piece is excluded by the mode test: a watch carries no has by its nature and
        /// earns money instead (<c>SaleDocumentItem.Profit</c>). What is left is a piece that should
        /// have a has and has none: sold before either seal existed, or sold with a card nobody
        /// finished — a missing purity, weight or işçilik leaves both <c>Product.SoldFineValue</c> and
        /// the fiş's own leg unvalued, since they are one call.
        /// </remarks>
        public bool Unvalued { get; init; }

        public long DaysToSell { get; init; }
    }

    /// <summary>
    /// The one projection every aggregation below composes on: each sold piece beside the has it left
    /// the shop at.
    /// </summary>
    /// <remarks>
    /// <para><b>The row's own seal first, the document's second, and never their sum.</b>
    /// <c>Product.SoldFineValue</c> is written by every door a piece leaves the shelf by, so it is the
    /// figure for this row's current sale; <c>DocumentSeal.PerProduct</c> answers for the sales made
    /// before that column existed. A piece can carry both — the fiş door writes both, at one call, with
    /// one number — so this is a <c>COALESCE</c>: adding them would count one sale twice. It cannot
    /// carry two <i>different</i> figures, because the only way a fiş-sold piece returns to the shelf is
    /// <c>CancelSaleDocumentCommand</c> (<c>MarkAsAvailableCommand</c> refuses a piece a completed
    /// document holds), and cancelling drops the leg from the subquery and clears the row's seal
    /// together.</para>
    ///
    /// <para><b>A left join, because a sold piece may have neither.</b> A sale from before both seals
    /// matches nothing, so the join has to keep the sale and lose only its has. It collapses to one
    /// <c>LEFT JOIN</c> against a grouped derived table, pinned in <c>SalesProjectionTests</c>.</para>
    ///
    /// <para><b>Two stages, so "there is no seal" is written once.</b> Stage one resolves the coalesce
    /// and answers that question; stage two spends the answer three times. EF collapses consecutive
    /// projections into one <c>SELECT</c>, so the split costs nothing at the database — the same
    /// arrangement <c>StockValuation</c> makes on the shelf side.</para>
    ///
    /// <para><b>The metal on the card picks the column, and may.</b> Neither seal carries a register of
    /// its own: a product leg is valued in the fiş's own metal and <c>FineValuation.OfProduct</c>
    /// refuses to put a silver piece on a gold fiş, and <c>Product.MarkSold</c> asks the same card. So
    /// the has is always denominated in the piece's own register — again as <c>StockValuation</c> does,
    /// and for the same reason: no rate converts one register into the other.</para>
    ///
    /// <para><b>Read live, and equivalent to a sealed register because the register is frozen.</b>
    /// <c>SoldPieceValuationLock</c> refuses an edit that moves <c>MetalType</c> or <c>PricingMode</c>
    /// under a sold piece, so the card this projection asks is the card the sale was made from. That is
    /// also what keeps <see cref="MeasuredSale.Unvalued"/> meaning what it says — a sold gram-based row
    /// cannot become fixed-cost, so it cannot leave both registers while the flag reads
    /// <c>false</c>.</para>
    /// </remarks>
    internal static IQueryable<MeasuredSale> Measure(IQueryable<Product> sold, IQueryable<SealedHas> onDocuments) =>
        (
            from p in sold
            join s in onDocuments on p.Id equals s.ProductId into matches
            from seal in matches.DefaultIfEmpty()
            select new { Product = p, Fine = p.SoldFineValue ?? (seal == null ? null : seal.FineValue) }
        ).Select(x => new MeasuredSale
        {
            SoldAt = x.Product.SoldAt!.Value,
            Year = x.Product.SoldAt.Value.Year,
            Month = x.Product.SoldAt.Value.Month,
            Day = x.Product.SoldAt.Value.Day,
            Hour = x.Product.SoldAt.Value.Hour,
            Purity = x.Product.Purity,
            CategoryId = x.Product.CategoryId,
            CategoryCode = x.Product.Category!.Code,
            StoreId = x.Product.StoreId,
            StoreName = x.Product.Store!.Name ?? string.Empty,
            SoldByUserId = x.Product.SoldByUserId,
            SellerName = x.Product.SoldByUserFullName ?? string.Empty,
            FineGold = x.Product.MetalType == MetalType.Gold ? x.Fine : null,
            FineSilver = x.Product.MetalType == MetalType.Silver ? x.Fine : null,
            Unvalued = x.Product.PricingMode == PricingMode.GramBased && x.Fine == null,
            // Translates to DATEDIFF(day, …). `(SoldAt - Created).TotalDays` does not translate at
            // all and would drag every sold row into memory.
            DaysToSell = EF.Functions.DateDiffDay(x.Product.Created, x.Product.SoldAt.Value),
        });

    /// <summary>
    /// A sale row narrowed to one dimension's key plus the three measures — the shape every cross-tab
    /// groups on. Named rather than anonymous so <see cref="CrossTabAsync"/> can be written once
    /// instead of once per dimension.
    /// </summary>
    /// <remarks><inheritdoc cref="MeasuredSale" path="/remarks/b"/> Same reason as
    /// <see cref="MeasuredSale"/>.</remarks>
    private sealed class KeyedSale
    {
        public int Year { get; init; }
        public int Month { get; init; }
        public int? Id { get; init; }
        public string Label { get; init; } = string.Empty;
        public decimal? FineGold { get; init; }
        public decimal? FineSilver { get; init; }
        public long DaysToSell { get; init; }
    }

    /// <summary>
    /// Month × dimension, aggregated in SQL. The four dimensions differ only in which column becomes
    /// <see cref="KeyedSale.Id"/> and which becomes <see cref="KeyedSale.Label"/>; the grouping and
    /// all four aggregates are identical, so they live here rather than being retyped four times and
    /// having to be kept in step by hand.
    /// </summary>
    private static Task<List<SalesCrossTabCell>> CrossTabAsync(
        IQueryable<KeyedSale> keyed,
        CancellationToken cancellationToken
    ) =>
        keyed
            .GroupBy(x => new
            {
                x.Year,
                x.Month,
                x.Id,
                x.Label,
            })
            .Select(g => new SalesCrossTabCell(
                g.Key.Year,
                g.Key.Month,
                g.Key.Id,
                g.Key.Label,
                g.Count(),
                g.Sum(x => x.FineGold),
                g.Sum(x => x.FineSilver),
                g.Sum(x => x.DaysToSell)
            ))
            .ToListAsync(cancellationToken);

    public async Task<Result<SalesReportDto>> Handle(GetSalesReportQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var window = new SalesWindow(now);
        var calendar = new SalesCalendar(now);

        // Captured into locals so they reach SQL as parameters rather than as member accesses on the
        // calendar that EF would have to evaluate on its own.
        var dayStart = calendar.DayStartUtc;
        var weekStart = calendar.WeekStartUtc;
        var monthStart = calendar.MonthStartUtc;
        var leaderStart = calendar.LeaderStartUtc;

        // No TenantId or IsDeleted predicate anywhere below — both are global query filters.
        var products = dbContext
            .Products.AsNoTracking()
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // All four seek IX_Products_TenantId_SoldAt, which is filtered on `SoldAt IS NOT NULL` and
        // carries every column MeasuredSale reads. Deliberately not `State == Sold`: DeleteProduct
        // and RestoreProduct move State without clearing the sale metadata, so filtering on state
        // would erase last March's sale from the report the day someone trashes that product. SQL's
        // `NULL >= x` is UNKNOWN, so never-sold rows drop out of the bounded ones without a second
        // predicate; the unbounded one says so explicitly.
        var sold = products.Where(p => p.SoldAt >= window.Start);
        var everSold = products.Where(p => p.SoldAt != null);
        var soldForLeaders = products.Where(p => p.SoldAt >= leaderStart);
        var soldRecently = products.Where(p => p.SoldAt >= calendar.HourlyStart);

        // The has a fiş sealed on its own document, for the sales that predate Product.SoldFineValue.
        // Built once and joined onto all four windows below — see DocumentSeal for why the sold side
        // reads a seal and never a fresh reading of the card.
        var onDocuments = DocumentSeal.PerProduct(dbContext);

        var sales = Measure(sold, onDocuments);

        // Round trips, awaited one after another. Task.WhenAll would be a bug, not an optimisation:
        // IApplicationDbContext is scoped and not thread-safe.
        //
        // The monthly totals stay their own query rather than being summed out of a cross-tab. The
        // headline number has to be exactly right, and deriving it would make it depend on whichever
        // dimension happened to be chosen to derive it from.
        var monthlyRows = await sales
            .GroupBy(x => new { x.Year, x.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Count = g.Count(),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
                // Counted here rather than in its own query: it is the same grouping the totals are
                // taken over, so the note under the headline covers exactly the months the headline does.
                Unvalued = g.Count(x => x.Unvalued),
                Days = g.Sum(x => x.DaysToSell),
            })
            .ToListAsync(cancellationToken);

        // Purity carries no label out of SQL: its display text is the karat number itself, which is
        // formatted below rather than in the database. Every other dimension already has a string
        // column to group on.
        var purityCells = await CrossTabAsync(
            sales.Select(x => new KeyedSale
            {
                Year = x.Year,
                Month = x.Month,
                Id = (int?)x.Purity,
                Label = string.Empty,
                FineGold = x.FineGold,
                FineSilver = x.FineSilver,
                DaysToSell = x.DaysToSell,
            }),
            cancellationToken
        );

        var categoryCells = await CrossTabAsync(
            sales.Select(x => new KeyedSale
            {
                Year = x.Year,
                Month = x.Month,
                Id = x.CategoryId,
                Label = x.CategoryCode,
                FineGold = x.FineGold,
                FineSilver = x.FineSilver,
                DaysToSell = x.DaysToSell,
            }),
            cancellationToken
        );

        var sellerCells = await CrossTabAsync(
            sales.Select(x => new KeyedSale
            {
                Year = x.Year,
                Month = x.Month,
                Id = x.SoldByUserId,
                Label = x.SellerName,
                FineGold = x.FineGold,
                FineSilver = x.FineSilver,
                DaysToSell = x.DaysToSell,
            }),
            cancellationToken
        );

        // Which of those sellers have since left. DeletedIdsAsync, not ResolveAsync: the label is
        // SoldByUserFullName, a snapshot taken at sale time, and replacing it with the account's
        // present name would rewrite history. Only the flag is wanted.
        //
        // Resolved inside the handler so it lands in the cached payload — CachingBehaviour sits
        // between here and the endpoint, and there is no seam after it. The cost is that a
        // just-deleted seller reads unmarked for up to the 15-minute TTL, which is the right trade
        // for an informational icon on a 24-month report.
        var deletedSellerIds = await dbContext.Users.DeletedIdsAsync(sellerCells.Select(c => c.Id), cancellationToken);

        // Skipped entirely when a store filter is active — a one-row breakdown of the store the
        // caller already picked is noise. Mirrors GetTenantReportQuery.
        List<SalesSeriesDto> byStore = [];

        if (!request.StoreId.HasValue)
        {
            var storeCells = await CrossTabAsync(
                sales.Select(x => new KeyedSale
                {
                    Year = x.Year,
                    Month = x.Month,
                    Id = x.StoreId,
                    Label = x.StoreName,
                    FineGold = x.FineGold,
                    FineSilver = x.FineSilver,
                    DaysToSell = x.DaysToSell,
                }),
                cancellationToken
            );

            byStore = window.BuildSeries(storeCells, ordinal: false);
        }

        // ============================================================
        // Daily grain
        // ============================================================

        // Unbounded on purpose — this is the only query on the page that reads the whole history, and
        // it is what makes "all-time record" mean all time. It stays affordable because it groups: a
        // decade of daily trading is a few thousand rows out of SQL, and only the last 400 of them
        // reach the wire.
        var dailyRows = await Measure(everSold, onDocuments)
            .GroupBy(x => new
            {
                x.Year,
                x.Month,
                x.Day,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                Count = g.Count(),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
            })
            .ToListAsync(cancellationToken);

        // Seller × category for the three pulse periods in one grouping. All three are conditional
        // sums over the same rows rather than their own queries — bounded by the pairs that actually
        // traded since `leaderStart`, which is sellers × categories at worst, not days × either.
        var leaderRows = await Measure(soldForLeaders, onDocuments)
            .GroupBy(x => new
            {
                x.SoldByUserId,
                x.SellerName,
                x.CategoryId,
            })
            .Select(g => new
            {
                g.Key.SoldByUserId,
                g.Key.SellerName,
                g.Key.CategoryId,
                DayCount = g.Count(x => x.SoldAt >= dayStart),
                // Outside the window contributes `null` rather than `0m`, which SUM skips — the same
                // sum, and the one spelling that keeps an unvalued sale out of the total instead of
                // reporting it as a piece given away.
                DayGold = g.Sum(x => x.SoldAt >= dayStart ? x.FineGold : null),
                DaySilver = g.Sum(x => x.SoldAt >= dayStart ? x.FineSilver : null),
                WeekCount = g.Count(x => x.SoldAt >= weekStart),
                WeekGold = g.Sum(x => x.SoldAt >= weekStart ? x.FineGold : null),
                WeekSilver = g.Sum(x => x.SoldAt >= weekStart ? x.FineSilver : null),
                // Conditional like the other two: the source opens at `leaderStart`, which reaches
                // back into last month whenever this week does.
                MonthCount = g.Count(x => x.SoldAt >= monthStart),
                MonthGold = g.Sum(x => x.SoldAt >= monthStart ? x.FineGold : null),
                MonthSilver = g.Sum(x => x.SoldAt >= monthStart ? x.FineSilver : null),
            })
            .ToListAsync(cancellationToken);

        var hourRows = await Measure(soldRecently, onDocuments)
            .GroupBy(x => x.Hour)
            .Select(g => new
            {
                Hour = g.Key,
                Count = g.Count(),
                Gold = g.Sum(x => x.FineGold),
                Silver = g.Sum(x => x.FineSilver),
            })
            .ToListAsync(cancellationToken);

        List<SalesDayDto> allDays =
        [
            .. dailyRows
                .Select(r => new SalesDayDto
                {
                    Date = new DateOnly(r.Year, r.Month, r.Day),
                    SaleCount = r.Count,
                    FineValueGoldGrams = FineTotal.Of(r.Gold),
                    FineValueSilverGrams = FineTotal.Of(r.Silver),
                })
                .OrderBy(d => d.Date),
        ];

        // ============================================================
        // Trend
        // ============================================================

        var monthCounts = new int[SalesWindow.MonthCount];
        var monthGold = new decimal[SalesWindow.MonthCount];
        var monthSilver = new decimal[SalesWindow.MonthCount];
        var monthUnvalued = new int[SalesWindow.MonthCount];
        var monthDays = new long[SalesWindow.MonthCount];

        foreach (var row in monthlyRows)
        {
            if (window.TryIndexOf(row.Year, row.Month, out var bucket))
            {
                monthCounts[bucket] = row.Count;
                // Zero rather than null once it lands in the grid: a month whose every sale was
                // unvalued summed to NULL in SQL, and the arrays below are added up, not reported.
                monthGold[bucket] = row.Gold ?? 0m;
                monthSilver[bucket] = row.Silver ?? 0m;
                monthUnvalued[bucket] = row.Unvalued;
                monthDays[bucket] = row.Days;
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
                    }
            ),
        ];

        // Scalar totals cover the displayed window only, so they line up with the series totals that
        // the ranking tables show and the stacked chart draws.
        var displayed = Enumerable.Range(0, SalesWindow.MonthCount).Where(SalesWindow.IsDisplayed).ToList();
        var totalCount = displayed.Sum(i => monthCounts[i]);
        var totalDays = displayed.Sum(i => monthDays[i]);

        return Result.Success(
            new SalesReportDto
            {
                TotalSaleCount = totalCount,
                TotalFineValueGoldGrams = FineTotal.Of(displayed.Sum(i => monthGold[i])),
                TotalFineValueSilverGrams = FineTotal.Of(displayed.Sum(i => monthSilver[i])),
                UnvaluedSaleCount = displayed.Sum(i => monthUnvalued[i]),
                AverageDaysToSell = totalCount > 0 ? (double)totalDays / totalCount : null,
                Monthly = monthly,
                // The karat number *is* the purity label — stamped here rather than in SQL, which has
                // no reason to format it. The client reads it either way (see the dashboard's
                // `purityLabel`); the raw number is what makes both readings possible.
                ByPurity = window.BuildSeries(
                    purityCells.Select(c =>
                        c with
                        {
                            Label = c.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                        }
                    ),
                    ordinal: true
                ),
                ByCategory = window.BuildSeries(categoryCells, ordinal: false),
                ByStore = byStore,
                BySeller = window.BuildSeries(sellerCells, ordinal: false, deletedSellerIds),
                Daily = [.. allDays.Where(d => d.Date >= calendar.DailyCutoff)],
                Records = SalesCalendar.BuildRecords(allDays),
                Leaders =
                [
                    .. leaderRows.Select(r => new PulseLeaderRowDto
                    {
                        SellerId = r.SoldByUserId,
                        SellerName = r.SellerName,
                        CategoryId = r.CategoryId,
                        Day = new PulseTotalsDto
                        {
                            SaleCount = r.DayCount,
                            FineValueGoldGrams = FineTotal.Of(r.DayGold),
                            FineValueSilverGrams = FineTotal.Of(r.DaySilver),
                        },
                        Week = new PulseTotalsDto
                        {
                            SaleCount = r.WeekCount,
                            FineValueGoldGrams = FineTotal.Of(r.WeekGold),
                            FineValueSilverGrams = FineTotal.Of(r.WeekSilver),
                        },
                        Month = new PulseTotalsDto
                        {
                            SaleCount = r.MonthCount,
                            FineValueGoldGrams = FineTotal.Of(r.MonthGold),
                            FineValueSilverGrams = FineTotal.Of(r.MonthSilver),
                        },
                    }),
                ],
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
