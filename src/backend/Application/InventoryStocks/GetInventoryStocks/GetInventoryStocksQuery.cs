using KuyumSmart.Application.InventoryStocks.Common;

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
        var pagedStocks = await dbContext
            .InventoryStocks.WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .Select(s => new
            {
                s.Id,
                StoreName = s.Store!.Name,
                s.Notes,
                s.Created,
                ScannedCount = s.Details.Count,
                s.TotalActiveInStore,
                s.FoundCount,
                s.MissingCount,
                s.UnknownCount,
            })
            .OrderBy(request.OrderBy ?? "Created desc")
            .ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        var dtos = pagedStocks
            .Items.Select(s =>
            {
                var matchPercentage =
                    s.TotalActiveInStore is > 0 && s.FoundCount.HasValue
                        ? Math.Min(100m, Math.Round((decimal)s.FoundCount.Value / s.TotalActiveInStore.Value * 100, 1))
                        : (decimal?)null;

                return new InventoryStockSummaryDto
                {
                    Id = s.Id,
                    StoreName = s.StoreName,
                    Notes = s.Notes,
                    Created = s.Created,
                    ScannedCount = s.ScannedCount,
                    TotalActiveInStore = s.TotalActiveInStore,
                    FoundCount = s.FoundCount,
                    MissingCount = s.MissingCount,
                    UnknownCount = s.UnknownCount,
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
