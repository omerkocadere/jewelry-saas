using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryStockSummaryDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryScanReportQuery, InventoryStockSummaryDto>,
        ITenantScoped
{
    public async Task<Result<InventoryStockSummaryDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        var stock = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.Id)
            .Select(s => new
            {
                s.Id,
                s.StoreId,
                StoreName = s.Store!.Name,
                s.Notes,
                s.Created,
                s.StockAtCount,
                s.FoundCount,
                s.MissingCount,
                s.SurplusCount,
                ScannedCount = s.Details!.Count,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (stock is null)
            return Result.Failure<InventoryStockSummaryDto>(InventoryStockErrors.NotFound(request.Id));

        var matchPercentage =
            stock.StockAtCount > 0
                ? Math.Min(100m, Math.Round((decimal)stock.FoundCount / stock.StockAtCount * 100, 1))
                : 0m;

        return new InventoryStockSummaryDto
        {
            Id = stock.Id,
            StoreId = stock.StoreId,
            StoreName = stock.StoreName,
            Notes = stock.Notes,
            Created = stock.Created,
            ScannedCount = stock.ScannedCount,
            StockAtCount = stock.StockAtCount,
            FoundCount = stock.FoundCount,
            MissingCount = stock.MissingCount,
            SurplusCount = stock.SurplusCount,
            MatchPercentage = matchPercentage,
        };
    }
}
