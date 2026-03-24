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

        // Total stores count (all active stores, not filtered by StoreId)
        var totalStores = await dbContext.Stores.AsNoTracking().CountAsync(cancellationToken);

        // Gold weight-based products only — excludes FixedCost and silver products from gold gram calculations.
        var gramBasedQuery = baseQuery.Where(p =>
            p.PricingMode == PricingMode.GramBased && p.MetalType == MetalType.Gold && p.Purity.HasValue
        );

        // ============================================================
        // Purity Distribution
        // ============================================================

        var purityData = await gramBasedQuery
            .GroupBy(p => p.Purity)
            .Select(g => new
            {
                Purity = g.Key,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
            })
            .ToListAsync(cancellationToken);

        // Calculate pure gold grams in memory using KaratFineness helper
        var purityDistribution = purityData
            .Select(g =>
            {
                var fineness = KaratFineness.GetFineness(g.Purity!.Value);
                return new PurityDistributionDto
                {
                    Purity = (int)g.Purity!.Value,
                    PurityLabel = $"{(int)g.Purity!.Value} Ayar",
                    ProductCount = g.ProductCount,
                    PureGoldGrams = Math.Round((g.TotalWeight ?? 0m) * fineness, 3),
                };
            })
            .OrderBy(p => p.Purity)
            .ToList();

        // Total pure gold grams (sum of all purity groups)
        var totalPureGoldGrams = purityDistribution.Sum(p => p.PureGoldGrams);

        // ============================================================
        // Category Distribution
        // ============================================================

        // Group by (category, purity) in SQL so the DB aggregates Sum(NetWeight) per purity.
        // KaratFineness.GetFineness() is not SQL-translatable, so fineness is applied after ToListAsync.
        var categoryData = await gramBasedQuery
            .GroupBy(p => new
            {
                p.CategoryId,
                CategoryName = p.Category!.Name,
                p.Purity,
            })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.CategoryName,
                g.Key.Purity,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.NetWeight),
            })
            .ToListAsync(cancellationToken);

        var categoryDistribution = categoryData
            .GroupBy(g => new { g.CategoryId, g.CategoryName })
            .Select(g => new CategoryDistributionDto
            {
                CategoryId = g.Key.CategoryId,
                CategoryName = g.Key.CategoryName,
                ProductCount = g.Sum(x => x.ProductCount),
                PureGoldGrams = Math.Round(
                    g.Sum(x => (x.TotalWeight ?? 0m) * KaratFineness.GetFineness(x.Purity!.Value)),
                    3
                ),
            })
            .OrderByDescending(c => c.ProductCount)
            .ToList();

        // ============================================================
        // Store Distribution (only if querying all stores)
        // ============================================================

        List<StoreDistributionDto> storeDistribution = [];

        if (!request.StoreId.HasValue)
        {
            var storeData = await gramBasedQuery
                .GroupBy(p => new
                {
                    p.StoreId,
                    StoreName = p.Store!.Name,
                    p.Purity,
                })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.StoreName,
                    g.Key.Purity,
                    ProductCount = g.Count(),
                    TotalWeight = g.Sum(p => p.NetWeight),
                })
                .ToListAsync(cancellationToken);

            storeDistribution =
            [
                .. storeData
                    .GroupBy(g => new { g.StoreId, g.StoreName })
                    .Select(g => new StoreDistributionDto
                    {
                        StoreId = g.Key.StoreId,
                        StoreName = g.Key.StoreName,
                        ProductCount = g.Sum(x => x.ProductCount),
                        PureGoldGrams = Math.Round(
                            g.Sum(x => (x.TotalWeight ?? 0m) * KaratFineness.GetFineness(x.Purity!.Value)),
                            3
                        ),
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
                TotalStores = totalStores,
                PurityDistribution = purityDistribution,
                CategoryDistribution = categoryDistribution,
                StoreDistribution = storeDistribution,
            }
        );
    }
}
