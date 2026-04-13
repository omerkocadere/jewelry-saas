using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

public sealed record GetInventoryStocksQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryStockSummaryDto>>,
        ITenantScoped
{
    public int? StoreId { get; init; }
}

internal sealed class GetInventoryStocksQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryStocksQuery, PaginatedList<InventoryStockSummaryDto>>,
        ITenantScoped
{
    public async Task<Result<PaginatedList<InventoryStockSummaryDto>>> Handle(
        GetInventoryStocksQuery request,
        CancellationToken cancellationToken
    )
    {
        // 1. Paginate at DB level first — apply optional store filter
        var pagedStocks = await dbContext
            .InventoryStocks.WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .Select(s => new
            {
                s.Id,
                StoreName = s.Store!.Name,
                s.Notes,
                s.Created,
                ScannedCount = s.Details.Count,
                FoundCount = s.Details.Count(d =>
                    d.Product!.StoreId == s.StoreId && d.Product.State == ProductState.Active
                ),
                s.StoreId,
            })
            .OrderBy(request.OrderBy ?? "Created desc")
            .ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        // 2. Fetch active product counts for only the stores present on this page —
        //    avoids scanning all tenant products when listing across many stores
        var pageStoreIds = pagedStocks.Items.Select(s => s.StoreId).Distinct().ToList();
        var activeCountsByStore =
            pageStoreIds.Count > 0
                ? await dbContext
                    .Products.AsNoTracking()
                    .Where(p => p.State == ProductState.Active && pageStoreIds.Contains(p.StoreId))
                    .GroupBy(p => p.StoreId)
                    .Select(g => new { StoreId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.StoreId, x => x.Count, cancellationToken)
                : [];

        // 3. Map to DTOs in memory — match percentage requires the pre-fetched active counts
        var dtos = pagedStocks
            .Items.Select(s =>
            {
                var totalActive = activeCountsByStore.GetValueOrDefault(s.StoreId);
                var matchPercentage =
                    totalActive > 0 ? Math.Min(100m, Math.Round((decimal)s.FoundCount / totalActive * 100, 1)) : 0m;

                return new InventoryStockSummaryDto
                {
                    Id = s.Id,
                    StoreName = s.StoreName,
                    Notes = s.Notes,
                    Created = s.Created,
                    ScannedCount = s.ScannedCount,
                    TotalActiveInStore = totalActive,
                    MatchPercentage = matchPercentage,
                };
            })
            .ToList();

        return new PaginatedList<InventoryStockSummaryDto>(
            dtos,
            pagedStocks.TotalCount,
            pagedStocks.PageNumber,
            pagedStocks.PageSize
        );
    }
}
