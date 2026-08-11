using System.Globalization;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// Sales analytics for the tenant dashboard: a 24-month trend plus month × dimension cross-tabs by
/// purity, category, store and seller. Cached per tenant, invalidated by <see cref="CacheTags.SalesReport"/>.
/// </summary>
/// <param name="StoreId">Optional store filter. Null = all stores.</param>
public sealed record GetSalesReportQuery(int? StoreId = null)
    : IQuery<SalesReportDto>,
        ICacheableQuery,
        ITenantScoped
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
    /// A sale row narrowed to one dimension's key plus the three measures — the shape every cross-tab
    /// groups on. Named rather than anonymous so <see cref="CrossTabAsync"/> can be written once
    /// instead of once per dimension.
    /// </summary>
    /// <remarks>
    /// <b>Init properties, not a positional record, and the call sites must use object-initializer
    /// syntax.</b> EF inlines the caller's <c>Select</c> into the <c>GroupBy</c> that follows, then
    /// has to resolve <c>x.Year</c> back to the column it came from. It can do that through a
    /// <c>MemberInit</c> and cannot do it through a constructor call — with positional parameters it
    /// bound the group key to the entire record, fineness arithmetic and all, and the query failed to
    /// translate outright. Verified against SQL Server, not reasoned about.
    /// </remarks>
    private sealed class KeyedSale
    {
        public int Year { get; init; }
        public int Month { get; init; }
        public int? Id { get; init; }
        public string Label { get; init; } = string.Empty;
        public decimal PureGold { get; init; }
        public decimal PureSilver { get; init; }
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
                g.Sum(x => x.PureGold),
                g.Sum(x => x.PureSilver),
                g.Sum(x => x.DaysToSell)
            ))
            .ToListAsync(cancellationToken);

    public async Task<Result<SalesReportDto>> Handle(GetSalesReportQuery request, CancellationToken cancellationToken)
    {
        var window = new SalesWindow(timeProvider.GetUtcNow());

        // Seeks IX_Products_TenantId_SoldAt. Deliberately not `State == Sold`: DeleteProduct and
        // RestoreProduct move State without clearing the sale metadata, so filtering on state would
        // erase last March's sale from the report the day someone trashes that product. SQL's
        // `NULL >= x` is UNKNOWN, so never-sold rows drop out without a second predicate.
        //
        // No TenantId or IsDeleted predicate here — both are global query filters.
        var sold = dbContext
            .Products.AsNoTracking()
            .Where(p => p.SoldAt >= window.Start)
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // One projection feeds all five aggregations. Fineness is resolved here, before any grouping,
        // so it lands in SQL exactly once per row.
        //
        // KaratFineness.* are consts — the compiler bakes them into the expression tree as literals.
        // KaratExtensions.GetFineness() is a dictionary lookup and cannot be translated (Karat.cs:80).
        //
        // The chain ends in `0m`, unlike the price expression in GetProductsQuery: there every row is
        // already known to be GramBased, here a FixedCost row, a null purity, or a purity belonging
        // to the other metal must contribute exactly zero rather than fall through to a last branch.
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
        var sales = sold.Select(p => new
        {
            Year = p.SoldAt!.Value.Year,
            Month = p.SoldAt!.Value.Month,
            p.Purity,
            p.CategoryId,
            CategoryCode = p.Category!.Code,
            p.StoreId,
            StoreName = p.Store!.Name ?? string.Empty,
            p.SoldByUserId,
            SellerName = p.SoldByUserFullName ?? string.Empty,
            PureGold =
                p.PricingMode == PricingMode.GramBased && p.MetalType == MetalType.Gold && p.NetWeight != null
                    ? p.NetWeight.Value
                        * (
                            p.Purity == Karat.Karat8 ? KaratFineness.Karat8Fineness
                            : p.Purity == Karat.Karat10 ? KaratFineness.Karat10Fineness
                            : p.Purity == Karat.Karat14 ? KaratFineness.Karat14Fineness
                            : p.Purity == Karat.Karat18 ? KaratFineness.Karat18Fineness
                            : p.Purity == Karat.Karat22 ? KaratFineness.Karat22Fineness
                            : p.Purity == Karat.Karat24 ? KaratFineness.Karat24Fineness
                            : 0m
                        )
                    : 0m,
            PureSilver =
                p.PricingMode == PricingMode.GramBased && p.MetalType == MetalType.Silver && p.NetWeight != null
                    ? p.NetWeight.Value
                        * (
                            p.Purity == Karat.Silver800 ? KaratFineness.Silver800Fineness
                            : p.Purity == Karat.Silver835 ? KaratFineness.Silver835Fineness
                            : p.Purity == Karat.Silver925 ? KaratFineness.Silver925Fineness
                            : p.Purity == Karat.Silver999 ? KaratFineness.Silver999Fineness
                            : 0m
                        )
                    : 0m,
            // Translates to DATEDIFF(day, …). `(SoldAt - Created).TotalDays` does not translate at
            // all and would drag every sold row into memory.
            DaysToSell = EF.Functions.DateDiffDay(p.Created, p.SoldAt!.Value),
        });
#pragma warning restore S3358

        // Five round trips, awaited one after another. Task.WhenAll would be a bug, not an
        // optimisation: IApplicationDbContext is scoped and not thread-safe.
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
                Gold = g.Sum(x => x.PureGold),
                Silver = g.Sum(x => x.PureSilver),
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
                PureGold = x.PureGold,
                PureSilver = x.PureSilver,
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
                PureGold = x.PureGold,
                PureSilver = x.PureSilver,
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
                PureGold = x.PureGold,
                PureSilver = x.PureSilver,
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
        var deletedSellerIds = await dbContext.Users.DeletedIdsAsync(
            sellerCells.Select(c => c.Id),
            cancellationToken
        );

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
                    PureGold = x.PureGold,
                    PureSilver = x.PureSilver,
                    DaysToSell = x.DaysToSell,
                }),
                cancellationToken
            );

            byStore = window.BuildSeries(storeCells, ordinal: false);
        }

        // ============================================================
        // Trend
        // ============================================================

        var monthCounts = new int[SalesWindow.MonthCount];
        var monthGold = new decimal[SalesWindow.MonthCount];
        var monthSilver = new decimal[SalesWindow.MonthCount];
        var monthDays = new long[SalesWindow.MonthCount];

        foreach (var row in monthlyRows)
        {
            if (window.TryIndexOf(row.Year, row.Month, out var bucket))
            {
                monthCounts[bucket] = row.Count;
                monthGold[bucket] = row.Gold;
                monthSilver[bucket] = row.Silver;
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
                        PureGoldGrams = Math.Round(monthGold[i], 3),
                        PureSilverGrams = Math.Round(monthSilver[i], 3),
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
                TotalPureGoldGrams = Math.Round(displayed.Sum(i => monthGold[i]), 3),
                TotalPureSilverGrams = Math.Round(displayed.Sum(i => monthSilver[i]), 3),
                AverageDaysToSell = totalCount > 0 ? (double)totalDays / totalCount : null,
                Monthly = monthly,
                // The karat number *is* the purity label — stamped here rather than in SQL, which has
                // no reason to format it. The client reads it either way (see the dashboard's
                // `purityLabel`); the raw number is what makes both readings possible.
                ByPurity = window.BuildSeries(
                    purityCells.Select(c => c with
                    {
                        Label = c.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    }),
                    ordinal: true
                ),
                ByCategory = window.BuildSeries(categoryCells, ordinal: false),
                ByStore = byStore,
                BySeller = window.BuildSeries(sellerCells, ordinal: false, deletedSellerIds),
            }
        );
    }
}
