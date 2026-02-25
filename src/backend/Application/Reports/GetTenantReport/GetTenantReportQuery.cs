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
        StoreId.HasValue ? $"{nameof(GetTenantReportQuery)}:store:{StoreId}" : GetType().Name;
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
        var totalStores = await dbContext.Stores.AsNoTracking().CountAsync(s => !s.IsDeleted, cancellationToken);

        // ============================================================
        // Purity Distribution
        // ============================================================

        var purityData = await baseQuery
            .GroupBy(p => p.Purity)
            .Select(g => new
            {
                Purity = g.Key,
                ProductCount = g.Count(),
                TotalWeight = g.Sum(p => p.WeightInGrams),
            })
            .ToListAsync(cancellationToken);

        // Calculate pure gold grams in memory using KaratPurity helper
        var purityDistribution = purityData
            .Select(g =>
            {
                var multiplier = KaratPurity.GetMultiplier(g.Purity);
                return new PurityDistributionDto
                {
                    Purity = (int)g.Purity,
                    PurityLabel = $"{(int)g.Purity} Ayar",
                    ProductCount = g.ProductCount,
                    PureGoldGrams = Math.Round(g.TotalWeight * multiplier, 3),
                };
            })
            .OrderBy(p => p.Purity)
            .ToList();

        // Total pure gold grams (sum of all purity groups)
        var totalPureGoldGrams = purityDistribution.Sum(p => p.PureGoldGrams);

        // ============================================================
        // Category Distribution
        // ============================================================

        var categoryData = await baseQuery
            .GroupBy(p => new { p.CategoryId, p.Category!.Name })
            .Select(g => new
            {
                g.Key.CategoryId,
                g.Key.Name,
                ProductCount = g.Count(),
                Products = g.Select(p => new { p.WeightInGrams, p.Purity }).ToList(),
            })
            .ToListAsync(cancellationToken);

        // Calculate pure gold grams per category
        var categoryDistribution = categoryData
            .Select(g => new CategoryDistributionDto
            {
                CategoryId = g.CategoryId,
                CategoryName = g.Name,
                ProductCount = g.ProductCount,
                PureGoldGrams = Math.Round(
                    g.Products.Sum(p => p.WeightInGrams * KaratPurity.GetMultiplier(p.Purity)),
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
            var storeData = await baseQuery
                .GroupBy(p => new { p.StoreId, p.Store!.Name })
                .Select(g => new
                {
                    g.Key.StoreId,
                    g.Key.Name,
                    ProductCount = g.Count(),
                    Products = g.Select(p => new { p.WeightInGrams, p.Purity }).ToList(),
                })
                .ToListAsync(cancellationToken);

            storeDistribution = storeData
                .Select(g => new StoreDistributionDto
                {
                    StoreId = g.StoreId,
                    StoreName = g.Name,
                    ProductCount = g.ProductCount,
                    PureGoldGrams = Math.Round(
                        g.Products.Sum(p => p.WeightInGrams * KaratPurity.GetMultiplier(p.Purity)),
                        3
                    ),
                })
                .OrderByDescending(s => s.ProductCount)
                .ToList();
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
