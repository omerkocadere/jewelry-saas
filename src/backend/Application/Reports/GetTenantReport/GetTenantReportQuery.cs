using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Reports.GetTenantReport;

/// <summary>
/// Query to retrieve tenant report dashboard statistics.
/// Aggregates product data by purity, category, and store.
/// Cached per tenant with tag-based invalidation on product mutations.
/// </summary>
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

    /// <summary>The frontend paginates this 10 rows at a time, so 20 is two pages rather than one
    /// long scroll — enough to act on without turning the card into the full product list.</summary>
    private const int OldestProductCount = 20;

    /// <summary>
    /// Window for the per-category selling rate behind <see cref="CategoryDistributionDto.RecentSaleCount"/>.
    /// Ninety days rather than three calendar months, so the rate never depends on how far into the
    /// current month the page happens to be loaded.
    /// </summary>
    private const int RecentSalesDays = 90;

    public async Task<Result<TenantReportDto>> Handle(GetTenantReportQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // Base query: Active products only. Tenant filter is auto-applied by EF Core global filter.
        var baseQuery = dbContext
            .Products.AsNoTracking()
            .Where(p => p.State == ProductState.Active)
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // The one query on this page that looks at sold rows rather than active ones — it seeks
        // IX_Products_TenantId_SoldAt, not the active set, so it is deliberately not derived from
        // `baseQuery`. Filtering on SoldAt rather than State matches the sales report: trashing a
        // product must not retroactively erase the sale that set this rate.
        var recentSalesQuery = dbContext
            .Products.AsNoTracking()
            .Where(p => p.SoldAt >= now.AddDays(-RecentSalesDays))
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // ============================================================
        // Summary Statistics
        // ============================================================

        // Three counts, one scan. They differ only in their predicate, and EF turns a filtered
        // `Count` inside a group into `COUNT(CASE WHEN … THEN 1 END)` — so asking for them together
        // costs one pass over the active set instead of three.
        //
        // Weightless is the products counted in TotalProducts that contribute nothing to either
        // weight total. Its definition matches the UI note verbatim: a GramBased product with a gross
        // weight but no purity lands in no purity bucket, so counting only NULL gross weight would
        // miss it.
        var counts = await baseQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                FixedCost = g.Count(p => p.PricingMode == PricingMode.FixedCost),
                Weightless = g.Count(p =>
                    p.PricingMode != PricingMode.GramBased
                    || p.Purity == null
                    || p.MetalType == null
                    || p.GrossWeight == null
                    || p.NetWeight == null
                ),
            })
            // A tenant with no active products produces no group at all, not a row of zeroes.
            .FirstOrDefaultAsync(cancellationToken);

        var totalProducts = counts?.Total ?? 0;
        var totalFixedCostProducts = counts?.FixedCost ?? 0;
        var totalWeightlessProducts = counts?.Weightless ?? 0;

        // GramBased sub-queries by metal type
        var goldGramBasedQuery = baseQuery.Where(p =>
            p.PricingMode == PricingMode.GramBased && p.MetalType == MetalType.Gold && p.Purity != null
        );
        var silverGramBasedQuery = baseQuery.Where(p =>
            p.PricingMode == PricingMode.GramBased && p.MetalType == MetalType.Silver && p.Purity != null
        );

        // ============================================================
        // Purity Distributions
        // ============================================================

        // Both metals in one pass: the two aggregates were identical apart from the metal, which is
        // cheaper as a second group key than as a second scan of the same rows. Split back out in
        // memory — a handful of purity levels, so the split costs nothing.
        var purityData = await baseQuery
            .Where(p => p.PricingMode == PricingMode.GramBased && p.MetalType != null && p.Purity != null)
            .GroupBy(p => new { p.MetalType, p.Purity })
            .Select(g => new
            {
                g.Key.MetalType,
                Purity = g.Key.Purity,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
                TotalGrossWeight = g.Sum(p => p.GrossWeight),
            })
            .ToListAsync(cancellationToken);

        var goldPurityData = purityData.Where(g => g.MetalType == MetalType.Gold).ToList();
        var silverPurityData = purityData.Where(g => g.MetalType == MetalType.Silver).ToList();

        // Calculate pure metal grams in memory using KaratExtensions helper
        var goldPurityDistribution = goldPurityData
            .Select(g => new PurityDistributionDto
            {
                Purity = (int)g.Purity!.Value,
                ProductCount = g.ProductCount,
                PureMetalGrams = Math.Round((g.TotalWeight ?? 0m) * g.Purity.Value.GetFineness(), 3),
                GrossWeightGrams = g.TotalGrossWeight ?? 0m,
            })
            .OrderBy(p => p.Purity)
            .ToList();

        var silverPurityDistribution = silverPurityData
            .Select(g => new PurityDistributionDto
            {
                Purity = (int)g.Purity!.Value,
                ProductCount = g.ProductCount,
                PureMetalGrams = Math.Round((g.TotalWeight ?? 0m) * g.Purity.Value.GetFineness(), 3),
                GrossWeightGrams = g.TotalGrossWeight ?? 0m,
            })
            .OrderBy(p => p.Purity)
            .ToList();

        // Compute totals from raw purity data to avoid accumulated per-row rounding error
        var totalPureGoldGrams = Math.Round(
            goldPurityData.Sum(g => (g.TotalWeight ?? 0m) * g.Purity!.Value.GetFineness()),
            3
        );
        var totalPureSilverGrams = Math.Round(
            silverPurityData.Sum(g => (g.TotalWeight ?? 0m) * g.Purity!.Value.GetFineness()),
            3
        );

        var totalGrossGoldGrams = goldPurityData.Sum(g => g.TotalGrossWeight ?? 0m);
        var totalGrossSilverGrams = silverPurityData.Sum(g => g.TotalGrossWeight ?? 0m);

        // ============================================================
        // Category Distribution
        // ============================================================

        // All products grouped by category for ProductCount (includes FixedCost and all metal types)
        var allCategoryCounts = await baseQuery
            .GroupBy(p => new { p.CategoryId, CategoryName = p.Category!.Name ?? string.Empty })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.CategoryName,
                ProductCount = g.Count(),
            })
            .ToListAsync(cancellationToken);

        // Gold and silver gram data by (category, purity) — KaratFineness applied after ToListAsync
        var categoryGoldData = await goldGramBasedQuery
            .GroupBy(p => new { p.CategoryId, p.Purity })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.Purity,
                TotalWeight = g.Sum(p => p.NetWeight),
                TotalGrossWeight = g.Sum(p => p.GrossWeight),
            })
            .ToListAsync(cancellationToken);

        var categorySilverData = await silverGramBasedQuery
            .GroupBy(p => new { p.CategoryId, p.Purity })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.Purity,
                TotalWeight = g.Sum(p => p.NetWeight),
                TotalGrossWeight = g.Sum(p => p.GrossWeight),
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

        // Grouped once so each row costs four O(1) lookups instead of four scans of the whole list.
        var goldByCategory = categoryGoldData.ToLookup(x => x.CategoryId);
        var silverByCategory = categorySilverData.ToLookup(x => x.CategoryId);

        // A category that sold its last piece has no active product left, so it forms no group in
        // `allCategoryCounts` — and it is the single row the supply table most needs, since an empty
        // shelf against a live selling rate is zero months of cover. Folded back in from the sales
        // side with `ProductCount = 0`; without this the one category that has run out is the one the
        // dashboard cannot report.
        var stockedCategoryIds = allCategoryCounts.Select(c => c.CategoryId).ToHashSet();

        var categoryDistribution = allCategoryCounts
            .Select(c => (c.CategoryId, c.CategoryName, c.ProductCount))
            .Concat(
                recentCategorySales
                    .Where(s => !stockedCategoryIds.Contains(s.CategoryId))
                    .Select(s => (s.CategoryId, s.CategoryName, ProductCount: 0))
            )
            .Select(cat => new CategoryDistributionDto
            {
                CategoryId = cat.CategoryId,
                CategoryName = cat.CategoryName,
                ProductCount = cat.ProductCount,
                RecentSaleCount = saleCountByCategory.GetValueOrDefault(cat.CategoryId),
                PureGoldGrams = Math.Round(
                    goldByCategory[cat.CategoryId]
                        .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness()),
                    3
                ),
                PureSilverGrams = Math.Round(
                    silverByCategory[cat.CategoryId]
                        .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness()),
                    3
                ),
                GrossGoldGrams = goldByCategory[cat.CategoryId].Sum(x => x.TotalGrossWeight ?? 0m),
                GrossSilverGrams = silverByCategory[cat.CategoryId]
                    .Sum(x => x.TotalGrossWeight ?? 0m),
            })
            .OrderByDescending(c => c.ProductCount)
            .ToList();

        // ============================================================
        // Store Distribution (only if querying all stores)
        // ============================================================

        List<StoreDistributionDto> storeDistribution = [];

        if (!request.StoreId.HasValue)
        {
            var allStoreCounts = await baseQuery
                .GroupBy(p => new { p.StoreId, StoreName = p.Store!.Name ?? string.Empty })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.StoreName,
                    ProductCount = g.Count(),
                })
                .ToListAsync(cancellationToken);

            var storeGoldData = await goldGramBasedQuery
                .GroupBy(p => new { p.StoreId, p.Purity })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.Purity,
                    TotalWeight = g.Sum(p => p.NetWeight),
                    TotalGrossWeight = g.Sum(p => p.GrossWeight),
                })
                .ToListAsync(cancellationToken);

            var storeSilverData = await silverGramBasedQuery
                .GroupBy(p => new { p.StoreId, p.Purity })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.Purity,
                    TotalWeight = g.Sum(p => p.NetWeight),
                    TotalGrossWeight = g.Sum(p => p.GrossWeight),
                })
                .ToListAsync(cancellationToken);

            // Same grouping as the category block above — one pass, then O(1) lookups per row.
            var goldByStore = storeGoldData.ToLookup(x => x.StoreId);
            var silverByStore = storeSilverData.ToLookup(x => x.StoreId);

            storeDistribution =
            [
                .. allStoreCounts
                    .Select(store => new StoreDistributionDto
                    {
                        StoreId = store.StoreId,
                        StoreName = store.StoreName,
                        ProductCount = store.ProductCount,
                        PureGoldGrams = Math.Round(
                            goldByStore[store.StoreId]
                                .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness()),
                            3
                        ),
                        PureSilverGrams = Math.Round(
                            silverByStore[store.StoreId]
                                .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness()),
                            3
                        ),
                        GrossGoldGrams = goldByStore[store.StoreId]
                            .Sum(x => x.TotalGrossWeight ?? 0m),
                        GrossSilverGrams = silverByStore[store.StoreId]
                            .Sum(x => x.TotalGrossWeight ?? 0m),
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
        var agingData = await baseQuery
            .Select(p => new
            {
                Bucket = p.Created >= bandEnd[0] ? 0
                    : p.Created >= bandEnd[1] ? 1
                    : p.Created >= bandEnd[2] ? 2
                    : lastBand,
                p.PricingMode,
                p.MetalType,
                p.Purity,
                p.NetWeight,
            })
            // Grouped with purity still intact so the fineness multiplication happens in memory,
            // exactly as every other weight total on this page does. At most four buckets × a
            // handful of purities, so the extra rows cost nothing and the arithmetic stays in one
            // place instead of being duplicated as a ten-branch CASE inside SQL.
            .GroupBy(x => new
            {
                x.Bucket,
                x.PricingMode,
                x.MetalType,
                x.Purity,
            })
            .Select(g => new
            {
                g.Key.Bucket,
                g.Key.PricingMode,
                g.Key.MetalType,
                g.Key.Purity,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(x => x.NetWeight),
            })
            .ToListAsync(cancellationToken);
#pragma warning restore S3358

        var agingByBucket = agingData.ToLookup(x => x.Bucket);

        var stockAgeBuckets = AgeBuckets
            .Select((bounds, index) =>
            {
                var rows = agingByBucket[index].ToList();

                decimal PureGrams(MetalType metal) =>
                    Math.Round(
                        rows.Where(x =>
                                x.PricingMode == PricingMode.GramBased && x.MetalType == metal && x.Purity != null
                            )
                            .Sum(x => (x.TotalWeight ?? 0m) * x.Purity!.Value.GetFineness()),
                        3
                    );

                return new StockAgeBucketDto
                {
                    FromDays = bounds.From,
                    ToDays = bounds.To,
                    ProductCount = rows.Sum(x => x.ProductCount),
                    PureGoldGrams = PureGrams(MetalType.Gold),
                    PureSilverGrams = PureGrams(MetalType.Silver),
                };
            })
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
        // Build Response
        // ============================================================

        return Result.Success(
            new TenantReportDto
            {
                TotalProducts = totalProducts,
                TotalPureGoldGrams = totalPureGoldGrams,
                TotalPureSilverGrams = totalPureSilverGrams,
                TotalFixedCostProducts = totalFixedCostProducts,
                TotalGrossGoldGrams = totalGrossGoldGrams,
                TotalGrossSilverGrams = totalGrossSilverGrams,
                TotalWeightlessProducts = totalWeightlessProducts,
                GoldPurityDistribution = goldPurityDistribution,
                SilverPurityDistribution = silverPurityDistribution,
                CategoryDistribution = categoryDistribution,
                RecentSalesDays = RecentSalesDays,
                StoreDistribution = storeDistribution,
                StockAgeBuckets = stockAgeBuckets,
                OldestProducts = oldestProducts,
            }
        );
    }
}
