using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryStockReportDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<GetInventoryScanReportQuery, InventoryStockReportDto>
{
    public async Task<Result<InventoryStockReportDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        // Narrowed like the list and the scan's products: a scan the caller may not open answers
        // exactly as one that does not exist, and the breakdown below is never read for it.
        var dto = await dbContext
            .InventoryStocks.AsNoTracking()
            .Accessible(currentUser)
            .Where(s => s.Id == request.Id)
            .Select(s => new InventoryStockReportDto
            {
                Id = s.Id,
                StoreId = s.StoreId,
                StoreName = s.StoreName,
                CategoryId = s.CategoryId,
                CategoryName = s.CategoryName,
                Purity = s.Purity,
                Notes = s.Notes,
                Created = s.Created,
                CreatedBy = s.CreatedBy,
                // DisplayName and the participants' names are resolved after this query — see below.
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
                        ScansCount = p.ScansCount,
                        LastScanAt = p.LastScanAt,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<InventoryStockReportDto>(InventoryStockErrors.NotFound(request.Id));

        var names = await dbContext.Users.ResolveAsync(
            [dto.CreatedBy, .. dto.Participants.Select(p => (int?)p.UserId)],
            cancellationToken
        );

        // The header name still comes *via* the participant list rather than straight off CreatedBy.
        // An RFID scan whose creator never joined leaves it blank, and the report reads that blank as
        // "RFID terminal" — resolving CreatedBy directly would silently retire that label.
        var creatorJoined = dto.Participants.Exists(p => (int?)p.UserId == dto.CreatedBy);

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

        // Roll the finest-grain rows up two ways. Both partition the same base, so one helper sums
        // the twelve buckets; each call supplies only its grouping key. CategoryName is frozen off
        // the snapshot (historically accurate, matches the Scope tag); Max mirrors the SQL's
        // MAX(CategoryName) so the label stays deterministic even if a category was renamed mid-scan
        // (Stock rows freeze at scan-open, Surplus rows at scan-close — see RFID_SPs.sql).
        var purityBreakdowns = rows.GroupBy(r => (r.MetalType, r.Purity))
            .Select(g => RollUp(g, new PurityBreakdownDto { MetalType = g.Key.MetalType, Purity = g.Key.Purity }))
            .ToList();

        var categoryBreakdowns = rows.GroupBy(r => r.CategoryId)
            .Select(g =>
                RollUp(
                    g,
                    new CategoryBreakdownDto
                    {
                        CategoryId = g.Key,
                        CategoryName = g.Max(r => r.CategoryName) ?? string.Empty,
                    }
                )
            )
            .ToList();

        return dto with
        {
            Creator = creatorJoined ? names.Get(dto.CreatedBy) : null,
            Participants = dto.Participants.WithNames(names),
            PurityBreakdowns = purityBreakdowns.AsReadOnly(),
            CategoryBreakdowns = categoryBreakdowns.AsReadOnly(),
        };
    }

    // Sums the twelve scan buckets over a group into a copy of the key-carrying seed. The seed's
    // grouping key is preserved; only the metric fields on the shared base are overwritten.
    private static T RollUp<T>(IEnumerable<ScanBreakdownRow> group, T seed)
        where T : ScanBucketMetrics =>
        seed with
        {
            StockAtCount = group.Sum(x => x.StockAtCount),
            StockGrossWeight = group.Sum(x => x.StockGrossWeight),
            FoundCount = group.Sum(x => x.FoundCount),
            FoundGrossWeight = group.Sum(x => x.FoundGrossWeight),
            MissingCount = group.Sum(x => x.MissingCount),
            MissingGrossWeight = group.Sum(x => x.MissingGrossWeight),
            SurplusCount = group.Sum(x => x.SurplusCount),
            SurplusGrossWeight = group.Sum(x => x.SurplusGrossWeight),
            StateChangedCount = group.Sum(x => x.StateChangedCount),
            StateChangedGrossWeight = group.Sum(x => x.StateChangedGrossWeight),
            TagsScannedCount = group.Sum(x => x.TagsScannedCount),
            TagsScannedGrossWeight = group.Sum(x => x.TagsScannedGrossWeight),
        };
}
