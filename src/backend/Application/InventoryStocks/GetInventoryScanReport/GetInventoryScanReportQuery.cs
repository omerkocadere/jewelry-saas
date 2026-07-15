using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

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
                CategoryId = s.CategoryId,
                CategoryName = s.CategoryName,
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

        int activeState = (int)ProductState.Active;

        // One pass over the snapshot set at the finest grain (metal × purity × category). The purity
        // and category breakdowns are then rolled up in memory — every bucket is a SUM, so both are
        // exact partitions of the same base and can never disagree. Scans the table once, not twice.
        var rows = await dbContext
            .Database.SqlQuery<ScanBreakdownRow>(
                $"""
                SELECT
                    s.MetalType,
                    s.Purity,
                    s.CategoryId,
                    MAX(s.CategoryName)                                                                                                          AS CategoryName,
                    SUM(CASE WHEN s.Kind = 1 THEN 1 ELSE 0 END)                                                                                  AS StockAtCount,
                    SUM(CASE WHEN s.Kind = 1 THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)                                                          AS StockGrossWeight,
                    SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NOT NULL
                                  AND (s.StateAtClose IS NULL OR s.StateAtClose = {activeState}) THEN 1 ELSE 0 END)                              AS FoundCount,
                    SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NOT NULL
                                  AND (s.StateAtClose IS NULL OR s.StateAtClose = {activeState}) THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)       AS FoundGrossWeight,
                    SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NULL
                                  AND (s.StateAtClose IS NULL OR s.StateAtClose = {activeState}) THEN 1 ELSE 0 END)                              AS MissingCount,
                    SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NULL
                                  AND (s.StateAtClose IS NULL OR s.StateAtClose = {activeState}) THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)       AS MissingGrossWeight,
                    SUM(CASE WHEN s.Kind = 1 AND s.StateAtClose IS NOT NULL
                                  AND s.StateAtClose != {activeState} THEN 1 ELSE 0 END)                                                         AS StateChangedCount,
                    SUM(CASE WHEN s.Kind = 1 AND s.StateAtClose IS NOT NULL
                                  AND s.StateAtClose != {activeState} THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)                                  AS StateChangedGrossWeight,
                    SUM(CASE WHEN s.Kind = 2 THEN 1 ELSE 0 END)                                                                                  AS SurplusCount,
                    SUM(CASE WHEN s.Kind = 2 THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)                                                          AS SurplusGrossWeight,
                    SUM(CASE WHEN d.ProductId IS NOT NULL THEN 1 ELSE 0 END)                                                                     AS TagsScannedCount,
                    SUM(CASE WHEN d.ProductId IS NOT NULL THEN ISNULL(s.GrossWeight, 0) ELSE 0 END)                                              AS TagsScannedGrossWeight
                FROM InventoryStockProductSnapshots s
                LEFT JOIN InventoryStockDetails d
                    ON d.InventoryStockId = s.InventoryStockId AND d.ProductId = s.ProductId
                WHERE s.InventoryStockId = {request.Id}
                GROUP BY s.MetalType, s.Purity, s.CategoryId
                """
            )
            .ToListAsync(cancellationToken);

        var purityBreakdowns = rows.GroupBy(r => (r.MetalType, r.Purity))
            .Select(g => new PurityBreakdownDto
            {
                MetalType = g.Key.MetalType,
                Purity = g.Key.Purity,
                StockAtCount = g.Sum(x => x.StockAtCount),
                StockGrossWeight = g.Sum(x => x.StockGrossWeight),
                FoundCount = g.Sum(x => x.FoundCount),
                FoundGrossWeight = g.Sum(x => x.FoundGrossWeight),
                MissingCount = g.Sum(x => x.MissingCount),
                MissingGrossWeight = g.Sum(x => x.MissingGrossWeight),
                SurplusCount = g.Sum(x => x.SurplusCount),
                SurplusGrossWeight = g.Sum(x => x.SurplusGrossWeight),
                StateChangedCount = g.Sum(x => x.StateChangedCount),
                StateChangedGrossWeight = g.Sum(x => x.StateChangedGrossWeight),
                TagsScannedCount = g.Sum(x => x.TagsScannedCount),
                TagsScannedGrossWeight = g.Sum(x => x.TagsScannedGrossWeight),
            })
            .ToList();

        // CategoryName is frozen off the snapshot (historically accurate; matches the Scope tag).
        var categoryBreakdowns = rows.GroupBy(r => r.CategoryId)
            .Select(g => new CategoryBreakdownDto
            {
                CategoryId = g.Key,
                CategoryName = g.Max(x => x.CategoryName) ?? string.Empty,
                StockAtCount = g.Sum(x => x.StockAtCount),
                StockGrossWeight = g.Sum(x => x.StockGrossWeight),
                FoundCount = g.Sum(x => x.FoundCount),
                FoundGrossWeight = g.Sum(x => x.FoundGrossWeight),
                MissingCount = g.Sum(x => x.MissingCount),
                MissingGrossWeight = g.Sum(x => x.MissingGrossWeight),
                SurplusCount = g.Sum(x => x.SurplusCount),
                SurplusGrossWeight = g.Sum(x => x.SurplusGrossWeight),
                StateChangedCount = g.Sum(x => x.StateChangedCount),
                StateChangedGrossWeight = g.Sum(x => x.StateChangedGrossWeight),
                TagsScannedCount = g.Sum(x => x.TagsScannedCount),
                TagsScannedGrossWeight = g.Sum(x => x.TagsScannedGrossWeight),
            })
            .ToList();

        return dto with
        {
            PurityBreakdowns = purityBreakdowns.AsReadOnly(),
            CategoryBreakdowns = categoryBreakdowns.AsReadOnly(),
        };
    }
}
