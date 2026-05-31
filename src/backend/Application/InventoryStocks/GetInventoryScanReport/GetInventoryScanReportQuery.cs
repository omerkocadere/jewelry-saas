using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryStockReportDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryScanReportQuery, InventoryStockReportDto>
{
    public async Task<Result<InventoryStockReportDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        var dto = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.Id)
            .Select(s => new InventoryStockReportDto
            {
                Id = s.Id,
                StoreId = s.StoreId,
                StoreName = s.StoreName,
                Notes = s.Notes,
                Created = s.Created,
                CreatedBy = s.CreatedBy,
                DisplayName =
                    s.Participants.Where(p => (int?)p.UserId == s.CreatedBy)
                        .Select(p =>
                            (p.User!.FirstName + " " + p.User.LastName).Trim() != ""
                                ? (p.User.FirstName + " " + p.User.LastName).Trim()
                                : p.User.UserName ?? p.User.Email ?? ""
                        )
                        .FirstOrDefault()
                    ?? "",
                ScanType = s.ScanType,
                Status = s.Status,
                AutoCanceled = s.AutoCanceled,
                CanceledReason = s.CanceledReason,
                ClosedAt = s.ClosedAt,
                StockAtCount = s.StockAtCount,
                FoundCount = s.FoundCount,
                MissingCount = s.MissingCount,
                SurplusCount = s.SurplusCount,
                TagsScanned = s.TagsScanned,
                StateChangedCount = s.StateChangedCount,
                StockGrossWeightTotal = s.StockGrossWeightTotal,
                FoundGrossWeightTotal = s.FoundGrossWeightTotal,
                MissingGrossWeightTotal = s.MissingGrossWeightTotal,
                SurplusGrossWeightTotal = s.SurplusGrossWeightTotal,
                StateChangedGrossWeightTotal = s.StateChangedGrossWeightTotal,
                Participants = s
                    .Participants.Select(p => new ParticipantSummaryDto
                    {
                        UserId = p.UserId,
                        DisplayName =
                            (p.User!.FirstName + " " + p.User.LastName).Trim() != ""
                                ? (p.User.FirstName + " " + p.User.LastName).Trim()
                                : p.User.UserName ?? p.User.Email ?? "",
                        ScansCount = p.ScansCount,
                        LastScanAt = p.LastScanAt,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<InventoryStockReportDto>(InventoryStockErrors.NotFound(request.Id));

        return dto;
    }
}
