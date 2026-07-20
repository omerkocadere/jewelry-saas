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

internal sealed class GetTenantReportQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetTenantReportQuery, TenantReportDto>
{
    public async Task<Result<TenantReportDto>> Handle(GetTenantReportQuery request, CancellationToken cancellationToken)
    {
        // Base query: Active products only. Tenant filter is auto-applied by EF Core global filter.
        var baseQuery = dbContext
            .Products.AsNoTracking()
            .Where(p => p.State == ProductState.Active)
            .WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId!.Value);

        // ============================================================
        // Summary Statistics
        // ============================================================

        var totalProducts = await baseQuery.CountAsync(cancellationToken);

        // FixedCost product count (no purity/weight — informational)
        var totalFixedCostProducts = await baseQuery
            .Where(p => p.PricingMode == PricingMode.FixedCost)
            .CountAsync(cancellationToken);

        // Products counted in TotalProducts that contribute nothing to either weight total.
        // Definition matches the UI note verbatim — a GramBased product with a gross weight but
        // no purity lands in no purity bucket, so counting only NULL gross weight would miss it.
        var totalWeightlessProducts = await baseQuery.CountAsync(
            p =>
                p.PricingMode != PricingMode.GramBased
                || p.Purity == null
                || p.MetalType == null
                || p.GrossWeight == null
                || p.NetWeight == null,
            cancellationToken
        );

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

        var goldPurityData = await goldGramBasedQuery
            .GroupBy(p => p.Purity)
            .Select(g => new
            {
                Purity = g.Key,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
                TotalGrossWeight = g.Sum(p => p.GrossWeight),
            })
            .ToListAsync(cancellationToken);

        var silverPurityData = await silverGramBasedQuery
            .GroupBy(p => p.Purity)
            .Select(g => new
            {
                Purity = g.Key,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
                TotalGrossWeight = g.Sum(p => p.GrossWeight),
            })
            .ToListAsync(cancellationToken);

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

        // Grouped once so each row costs four O(1) lookups instead of four scans of the whole list.
        var goldByCategory = categoryGoldData.ToLookup(x => x.CategoryId);
        var silverByCategory = categorySilverData.ToLookup(x => x.CategoryId);

        var categoryDistribution = allCategoryCounts
            .Select(cat => new CategoryDistributionDto
            {
                CategoryId = cat.CategoryId,
                CategoryName = cat.CategoryName,
                ProductCount = cat.ProductCount,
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
                StoreDistribution = storeDistribution,
            }
        );
    }
}
