using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetTenantReport;

/// <summary>
/// Query to retrieve tenant report dashboard statistics.
/// Aggregates product data by purity, category, and store.
/// Cached per tenant with tag-based invalidation on product mutations.
/// </summary>
/// <remarks>
/// <b>TenantAdmin or SuperAdmin only</b> (<c>Reports.Map</c>), and that is what lets every has figure on
/// this response be the <i>valuation</i> has — net weight times milyem <i>plus işçilik</i>, the figure a
/// fiş counts a piece at. İşçilik beside a purity and a weight <i>is</i> the cost
/// (<c>ProductConfidentiality</c>), so a response carrying it may only reach the roles that may read what
/// the shop paid. A seller reaches the dashboard through no route at all; were one ever opened, this
/// figure would have to be recomputed at the nominal hallmark rather than merely hidden in a template.
/// <para>
/// See <c>StockValuation</c> for the rule itself and for why it is deliberately not the physical metal
/// the Varlıklarım screen counts.
/// </para>
/// </remarks>
/// <param name="StoreId">Optional store filter. Null = all stores.</param>
public sealed record GetTenantReportQuery(int? StoreId = null) : IQuery<TenantReportDto>, ICacheableQuery, ITenantScoped
{
    string ICacheableQuery.CacheKey =>
        StoreId.HasValue ? $"{nameof(GetTenantReportQuery)}:store:{StoreId}" : nameof(GetTenantReportQuery);
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.TenantReport];
}

internal sealed class GetTenantReportQueryHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : IQueryHandler<GetTenantReportQuery, TenantReportDto>
{
    /// <summary>
    /// Shelf-age bands, in days since creation. Fixed rather than configurable: a threshold a tenant
    /// can move is a threshold nobody can reason about across tenants, and these four are the bands
    /// a jeweler already thinks in — this month, this quarter, this half-year, and too long.
    /// </summary>
    private static readonly (int From, int? To)[] AgeBuckets = [(0, 30), (31, 90), (91, 180), (181, null)];

    /// <summary>
    /// One grouped slice of intake, reduced to what a <b>nominal</b> metal total is read from.
    /// </summary>
    /// <remarks>
    /// A named shape rather than the anonymous one the intake query projects, so <see cref="PureGrams"/>
    /// can take it at all — a local function cannot name an anonymous type.
    /// </remarks>
    private sealed record WeighedGroup(
        PricingMode PricingMode,
        MetalType? MetalType,
        Karat? Purity,
        decimal? TotalWeight
    );

    /// <summary>
    /// Pure metal grams of one colour across <paramref name="rows"/>, at the <b>nominal</b> hallmark —
    /// the physical metal, with no işçilik in it.
    /// </summary>
    /// <remarks>
    /// <para><b>The one figure on this response that is still nominal, and deliberately.</b> Every stock
    /// figure here counts işçilik in (see <c>StockValuation</c>); the daily intake series does not,
    /// because the client plots it against the sales report's daily series — which measures metal that
    /// left the shop at its hallmark — in one "what came in against what went out" chart. Two bars in one
    /// pair have to be the same substance: counted with labour on the intake side only, a shop in perfect
    /// balance would read as filling up by its own labour bill, every week, on the chart whose whole job
    /// is to answer that question.</para>
    ///
    /// <para>Only gram-priced pieces of that metal carrying a purity contribute: a fixed-price piece has
    /// no gram basis to weigh, and one with no purity on file has no fineness to multiply by. Rounded to
    /// three places in memory, as every other computed has figure on this page is.</para>
    /// </remarks>
    private static decimal PureGrams(IEnumerable<WeighedGroup> rows, MetalType metal) =>
        ValuationMath.RoundFineGrams(
            rows.Where(x => x.PricingMode == PricingMode.GramBased && x.MetalType == metal && x.Purity != null)
                .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness())
        );

    /// <summary>
    /// The module's fine-gram precision, applied once to a sum of unrounded per-piece valuations.
    /// </summary>
    /// <remarks>
    /// <b>Once, at the end.</b> <c>StockValuation</c> leaves every row unrounded precisely so this can be
    /// the only rounding between the shelf and the screen — a thousand-piece case rounded per row would
    /// carry a thousand roundings into one headline. <c>SUM</c> over an all-unvalued group returns
    /// <c>NULL</c>, which is nought grams valued rather than an absent figure.
    /// </remarks>
    private static decimal Fine(decimal? fineGrams) => ValuationMath.RoundFineGrams(fineGrams ?? 0m);

    /// <summary>The frontend paginates this 10 rows at a time, so 20 is two pages rather than one
    /// long scroll — enough to act on without turning the card into the full product list.</summary>
    private const int OldestProductCount = 20;

    /// <summary>
    /// Longest window for the per-category selling rate behind
    /// <see cref="CategoryDistributionDto.RecentSaleCount"/>. Ninety days rather than three calendar
    /// months, so the rate never depends on how far into the current month the page happens to be
    /// loaded.
    /// </summary>
    /// <remarks>
    /// A ceiling, not the window itself — a tenant younger than this trades in a shorter one, and
    /// <see cref="TenantReportDto.RecentSalesDays"/> carries whichever applies.
    /// </remarks>
    private const int MaxRecentSalesDays = 90;

    /// <summary>
    /// Shortest window the rate may be measured over, however young the tenant is.
    /// </summary>
    /// <remarks>
    /// <para><b>The rate is a per-month figure, so a window under a month has to be scaled up to
    /// produce one — and scaling up is what turns a young shop's noise into a page of red.</b> A
    /// tenant that imported its catalogue three days ago would otherwise divide by 0.1 months:
    /// six sales become sixty a month, and a category holding forty pieces reads 0.67 months of
    /// cover and lands in the supply table as <c>Kritik</c>. Every category does, at once.</para>
    ///
    /// <para>Thirty is the floor because thirty is the unit — clamped here the window can only ever
    /// be scaled <i>down</i>, never up, so a shop younger than a month reads as having more cover
    /// than it has rather than less. That is the direction to err in: an unnecessary "you have
    /// plenty" is ignorable, an unnecessary "you run out next week" on every line teaches the reader
    /// to stop reading the column.</para>
    ///
    /// <para>Note this is the opposite failure to the one <see cref="MaxRecentSalesDays"/>'s clamp
    /// was added for. Capping at the tenant's age fixes a rate that reads ~20% low on a 71-day-old
    /// shop; without a floor the same clamp over-corrects hardest on exactly the tenants it was
    /// meant to help.</para>
    /// </remarks>
    private const int MinRecentSalesDays = 30;

    public async Task<Result<TenantReportDto>> Handle(GetTenantReportQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // Base query: Active products only. Tenant filter is auto-applied by EF Core global filter.
        var baseQuery = dbContext
            .Products.AsNoTracking()
            .Where(p => p.State == ProductState.Active)
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // Every stock figure below is an aggregate over this one valuation — the rule lives there, not
        // here, so no two cards on the page can count a piece differently.
        var stock = StockValuation.Measure(baseQuery);

        // The rate's denominator has to be a window the shop actually traded in. A tenant whose first
        // product was stocked 71 days ago has not had 90 days of selling history, and dividing by 90
        // invents 19 empty days: every per-category rate lands ~20% low and every months-of-cover
        // figure ~25% optimistic — on precisely the young tenants a stock warning is most worth
        // getting right. The first stocked date is the anchor rather than the first sale, because the
        // days between stocking and the opening sale are real days of no demand and belong in the
        // denominator. Floored at MinRecentSalesDays — see there for why narrowing without a floor
        // fails harder than not narrowing at all.
        var firstStockedAt = await dbContext
            .Products.AsNoTracking()
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value)
            .Select(p => (DateTimeOffset?)p.Created)
            .MinAsync(cancellationToken);

        var recentSalesDays = firstStockedAt is null
            ? MaxRecentSalesDays
            : Math.Clamp(
                (int)Math.Ceiling((now - firstStockedAt.Value).TotalDays),
                MinRecentSalesDays,
                MaxRecentSalesDays
            );

        // The one query on this page that looks at sold rows rather than active ones — it seeks
        // IX_Products_TenantId_SoldAt, not the active set, so it is deliberately not derived from
        // `baseQuery`. Filtering on SoldAt rather than State matches the sales report: trashing a
        // product must not retroactively erase the sale that set this rate.
        var recentSalesQuery = dbContext
            .Products.AsNoTracking()
            .Where(p => p.SoldAt >= now.AddDays(-recentSalesDays))
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // ============================================================
        // Summary Statistics
        // ============================================================

        // Three counts, one scan. They differ only in their predicate, and EF turns a filtered
        // `Count` inside a group into `COUNT(CASE WHEN … THEN 1 END)` — so asking for them together
        // costs one pass over the active set instead of three.
        //
        // What counts as incomplete is `ValuedStock.Incomplete`'s business: it is the same question as
        // "can this piece be valued at all", and answering it twice is how the two answers drift.
        // FixedCost is deliberately not in there — a watch has no metal by its nature and is stock, not
        // a gap, and it is already counted beside this.
        var counts = await stock
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                FixedCost = g.Count(x => x.PricingMode == PricingMode.FixedCost),
                Incomplete = g.Count(x => x.Incomplete),
            })
            // A tenant with no active products produces no group at all, not a row of zeroes.
            .FirstOrDefaultAsync(cancellationToken);

        var totalProducts = counts?.Total ?? 0;
        var totalFixedCostProducts = counts?.FixedCost ?? 0;
        var totalIncompleteProducts = counts?.Incomplete ?? 0;

        // ============================================================
        // Purity Distributions
        // ============================================================

        // Both metals in one pass: the two aggregates were identical apart from the metal, which is
        // cheaper as a second group key than as a second scan of the same rows. Split back out in
        // memory — a handful of purity levels, so the split costs nothing.
        var purityData = await stock
            .Where(x => x.PricingMode == PricingMode.GramBased && x.MetalType != null && x.Purity != null)
            .GroupBy(x => new { x.MetalType, x.Purity })
            .Select(g => new
            {
                g.Key.MetalType,
                g.Key.Purity,
                ProductCount = g.Count(),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
                GrossGold = g.Sum(x => x.GrossGold),
                GrossSilver = g.Sum(x => x.GrossSilver),
            })
            .ToListAsync(cancellationToken);

        var goldPurityData = purityData.Where(g => g.MetalType == MetalType.Gold).ToList();
        var silverPurityData = purityData.Where(g => g.MetalType == MetalType.Silver).ToList();

        var goldPurityDistribution = goldPurityData
            .Select(g => new PurityDistributionDto
            {
                Purity = (int)g.Purity!.Value,
                ProductCount = g.ProductCount,
                FineCostGrams = Fine(g.FineGold),
                GrossWeightGrams = g.GrossGold ?? 0m,
            })
            .OrderBy(p => p.Purity)
            .ToList();

        var silverPurityDistribution = silverPurityData
            .Select(g => new PurityDistributionDto
            {
                Purity = (int)g.Purity!.Value,
                ProductCount = g.ProductCount,
                FineCostGrams = Fine(g.FineSilver),
                GrossWeightGrams = g.GrossSilver ?? 0m,
            })
            .OrderBy(p => p.Purity)
            .ToList();

        // Rounded from the raw per-piece sums rather than from the rows above, so the headline carries
        // one rounding rather than one per purity level.
        var totalFineCostGoldGrams = Fine(goldPurityData.Sum(g => g.FineGold));
        var totalFineCostSilverGrams = Fine(silverPurityData.Sum(g => g.FineSilver));

        var totalGrossGoldGrams = goldPurityData.Sum(g => g.GrossGold ?? 0m);
        var totalGrossSilverGrams = silverPurityData.Sum(g => g.GrossSilver ?? 0m);

        // ============================================================
        // Category Distribution
        // ============================================================

        // Counts, gross and has in one grouped read. It used to be three — one joining Category for the
        // names and counting every pricing mode, then one per metal for the weights — because the
        // fineness multiplication happened in memory and the metals had to be kept apart to get there.
        // Valued in SQL, one group answers all of it: the has columns exclude a fixed-cost piece by
        // being null for it, without a predicate saying so.
        var categoryData = await stock
            .GroupBy(x => new { x.CategoryId, x.CategoryName })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.CategoryName,
                ProductCount = g.Count(),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
                GrossGold = g.Sum(x => x.GrossGold),
                GrossSilver = g.Sum(x => x.GrossSilver),
            })
            .ToListAsync(cancellationToken);

        // Recent selling rate per category — see CategoryDistributionDto.RecentSaleCount. The name is
        // carried out of this query as well as out of the active-stock one because a sold-out category
        // appears on this side only, and a row with no name is a row the client cannot label.
        var recentCategorySales = await recentSalesQuery
            .GroupBy(p => new { p.CategoryId, CategoryName = p.Category!.Name ?? string.Empty })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.CategoryName,
                SaleCount = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var saleCountByCategory = recentCategorySales.ToDictionary(x => x.CategoryId, x => x.SaleCount);

        // A category that sold its last piece has no active product left, so it forms no group in
        // `categoryData` — and it is the single row the supply table most needs, since an empty
        // shelf against a live selling rate is zero months of cover. Folded back in from the sales
        // side with `ProductCount = 0`; without this the one category that has run out is the one the
        // dashboard cannot report.
        var stockedCategoryIds = categoryData.Select(c => c.CategoryId).ToHashSet();

        var categoryDistribution = categoryData
            .Select(c => new CategoryDistributionDto
            {
                CategoryId = c.CategoryId,
                CategoryName = c.CategoryName,
                ProductCount = c.ProductCount,
                RecentSaleCount = saleCountByCategory.GetValueOrDefault(c.CategoryId),
                FineCostGoldGrams = Fine(c.FineGold),
                FineCostSilverGrams = Fine(c.FineSilver),
                GrossGoldGrams = c.GrossGold ?? 0m,
                GrossSilverGrams = c.GrossSilver ?? 0m,
            })
            .Concat(
                recentCategorySales
                    .Where(s => !stockedCategoryIds.Contains(s.CategoryId))
                    .Select(s => new CategoryDistributionDto
                    {
                        CategoryId = s.CategoryId,
                        CategoryName = s.CategoryName,
                        ProductCount = 0,
                        RecentSaleCount = s.SaleCount,
                    })
            )
            .OrderByDescending(c => c.ProductCount)
            .ToList();

        // ============================================================
        // Store Distribution (only if querying all stores)
        // ============================================================

        List<StoreDistributionDto> storeDistribution = [];

        if (!request.StoreId.HasValue)
        {
            // One grouped read, for the same reason the category block above is one.
            var storeData = await stock
                .GroupBy(x => new { x.StoreId, x.StoreName })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.StoreName,
                    ProductCount = g.Count(),
                    FineGold = g.Sum(x => x.FineGold),
                    FineSilver = g.Sum(x => x.FineSilver),
                    GrossGold = g.Sum(x => x.GrossGold),
                    GrossSilver = g.Sum(x => x.GrossSilver),
                })
                .ToListAsync(cancellationToken);

            storeDistribution =
            [
                .. storeData
                    .Select(s => new StoreDistributionDto
                    {
                        StoreId = s.StoreId,
                        StoreName = s.StoreName,
                        ProductCount = s.ProductCount,
                        FineCostGoldGrams = Fine(s.FineGold),
                        FineCostSilverGrams = Fine(s.FineSilver),
                        GrossGoldGrams = s.GrossGold ?? 0m,
                        GrossSilverGrams = s.GrossSilver ?? 0m,
                    })
                    .OrderByDescending(s => s.ProductCount),
            ];
        }

        // ============================================================
        // Stock Age
        // ============================================================

        // Cutoffs are computed once and passed as parameters, so the bucket assignment is a plain
        // CASE over an indexed column — no per-row date arithmetic, and no dependency on a
        // provider-specific date function the way the sales report's shelf-life needs one.
        // `bandEnd[i]` is the oldest creation instant still inside band `i`, so the indices line up
        // with the buckets they gate and a product falls into the first band it is still inside.
        // Only the bounded bands get one; the open-ended last band is whatever is left.
        //
        // The chain below is spelled out per band rather than looped — EF needs a flat expression
        // tree — so it is coupled to `AgeBuckets` by hand: a fifth band needs a fifth branch here,
        // or its bucket would stay empty while band four silently absorbed everything past 180 days.
        var bandEnd = AgeBuckets.Where(b => b.To is not null).Select(b => now.AddDays(-b.To!.Value)).ToArray();
        var lastBand = AgeBuckets.Length - 1;

#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
        var agingData = await stock
            .GroupBy(x =>
                x.Created >= bandEnd[0] ? 0
                : x.Created >= bandEnd[1] ? 1
                : x.Created >= bandEnd[2] ? 2
                : lastBand
            )
            .Select(g => new
            {
                Bucket = g.Key,
                ProductCount = g.Count(),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
            })
            .ToListAsync(cancellationToken);
#pragma warning restore S3358

        var agingByBucket = agingData.ToDictionary(x => x.Bucket);

        var stockAgeBuckets = AgeBuckets
            .Select(
                (bounds, index) =>
                {
                    agingByBucket.TryGetValue(index, out var band);

                    return new StockAgeBucketDto
                    {
                        FromDays = bounds.From,
                        ToDays = bounds.To,
                        ProductCount = band?.ProductCount ?? 0,
                        FineCostGoldGrams = Fine(band?.FineGold),
                        FineCostSilverGrams = Fine(band?.FineSilver),
                    };
                }
            )
            .ToList();

        // Age is deliberately not computed here — see StaleProductDto. Ordering by Created is the
        // same thing and survives caching.
        var oldestProducts = await baseQuery
            .OrderBy(p => p.Created)
            .Take(OldestProductCount)
            .Select(p => new StaleProductDto
            {
                Id = p.Id,
                Code = p.Code,
                ProductName = p.ProductName,
                CategoryId = p.CategoryId,
                CategoryCode = p.Category!.Code,
                StoreName = p.Store!.Name ?? string.Empty,
                Created = p.Created,
            })
            .ToListAsync(cancellationToken);

        // ============================================================
        // Daily Intake
        // ============================================================

        // Cut on midnight rather than on `now` minus N days: a cutoff carrying the current
        // time-of-day would make the oldest bucket a partial day, and the client draws it as a whole
        // one. Seeks IX_Products_TenantId_Created.
        //
        // Over every state, not just Active — a piece taken in during March and sold in April was
        // still taken in during March, and a series that erased it the day it sold could not be read
        // against the sales series drawn beside it.
        var intakeFrom = new DateTimeOffset(
            DateOnly.FromDateTime(now.UtcDateTime).AddDays(-(ReportWindows.DailyDays - 1)).ToDateTime(TimeOnly.MinValue),
            TimeSpan.Zero
        );

        // Nominal, and it does not go through `StockValuation` — see PureGrams for why this one series
        // is measured in physical metal while every stock figure above counts işçilik in.
        //
        // Purity kept in the key so the fineness multiplication happens in memory, the same way every
        // weight total on this page used to. Bounded by days × the handful of purities a tenant
        // actually stocks.
        var intakeData = await dbContext
            .Products.AsNoTracking()
            .Where(p => p.Created >= intakeFrom)
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value)
            .GroupBy(p => new
            {
                p.Created.Year,
                p.Created.Month,
                p.Created.Day,
                p.PricingMode,
                p.MetalType,
                p.Purity,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.PricingMode,
                g.Key.MetalType,
                g.Key.Purity,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
            })
            .ToListAsync(cancellationToken);

        var dailyAdded = intakeData
            .GroupBy(x => new DateOnly(x.Year, x.Month, x.Day))
            .Select(day =>
            {
                var rows = day.Select(x => new WeighedGroup(x.PricingMode, x.MetalType, x.Purity, x.TotalWeight))
                    .ToList();

                return new InventoryDayDto
                {
                    Date = day.Key,
                    ProductCount = day.Sum(x => x.ProductCount),
                    PureGoldGrams = PureGrams(rows, MetalType.Gold),
                    PureSilverGrams = PureGrams(rows, MetalType.Silver),
                };
            })
            .OrderBy(d => d.Date)
            .ToList();

        // ============================================================
        // Build Response
        // ============================================================

        return Result.Success(
            new TenantReportDto
            {
                TotalProducts = totalProducts,
                TotalFineCostGoldGrams = totalFineCostGoldGrams,
                TotalFineCostSilverGrams = totalFineCostSilverGrams,
                TotalFixedCostProducts = totalFixedCostProducts,
                TotalGrossGoldGrams = totalGrossGoldGrams,
                TotalGrossSilverGrams = totalGrossSilverGrams,
                TotalIncompleteProducts = totalIncompleteProducts,
                GoldPurityDistribution = goldPurityDistribution,
                SilverPurityDistribution = silverPurityDistribution,
                CategoryDistribution = categoryDistribution,
                RecentSalesDays = recentSalesDays,
                StoreDistribution = storeDistribution,
                StockAgeBuckets = stockAgeBuckets,
                OldestProducts = oldestProducts,
                DailyAdded = dailyAdded,
            }
        );
    }
}
