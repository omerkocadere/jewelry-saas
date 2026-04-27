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

        return dto is null ? Result.Failure<InventoryStockSummaryDto>(InventoryStockErrors.NotFound(request.Id)) : dto;
    }
}
