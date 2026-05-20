using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryStockSummaryDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryScanReportQuery, InventoryStockSummaryDto>
{
    public async Task<Result<InventoryStockSummaryDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        var dto = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.Id)
            .ProjectToType<InventoryStockSummaryDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<InventoryStockSummaryDto>(InventoryStockErrors.NotFound(request.Id));

        // Round trip 1: scanned product IDs as a HashSet for O(1) lookup.
        var scannedProductIds = await dbContext
            .InventoryStockDetails.Where(d => d.InventoryStockId == request.Id && d.ProductId.HasValue)
            .Select(d => d.ProductId!.Value)
            .ToHashSetAsync(cancellationToken);

        // Round trip 2: snapshot weights only — project to a minimal anonymous type.
        var snapshots = await dbContext
            .InventoryStockProductSnapshots.Where(s => s.InventoryStockId == request.Id)
            .Select(s => new
            {
                s.Kind,
                s.ProductId,
                s.GrossWeight,
            })
            .ToListAsync(cancellationToken);

        // All weight totals computed in memory — no further DB round trips.
        var stockRows = snapshots.Where(s => s.Kind == SnapshotKind.Stock).ToList();
        var stockWeight = stockRows.Sum(s => s.GrossWeight ?? 0m);
        var foundWeight = stockRows.Where(s => scannedProductIds.Contains(s.ProductId)).Sum(s => s.GrossWeight ?? 0m);
        var surplusWeight = snapshots.Where(s => s.Kind == SnapshotKind.Surplus).Sum(s => s.GrossWeight ?? 0m);

        return dto with
        {
            StockGrossWeightTotal = stockWeight,
            FoundGrossWeightTotal = foundWeight,
            MissingGrossWeightTotal = stockWeight - foundWeight,
            SurplusGrossWeightTotal = surplusWeight,
        };
    }
}
