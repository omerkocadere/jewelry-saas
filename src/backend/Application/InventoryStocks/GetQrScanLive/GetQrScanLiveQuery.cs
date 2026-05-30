using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetQrScanLive;

/// <summary>
/// Live snapshot of a QR-scan session — counts, participants, and the most recent scans.
/// Status is returned even after Close/Cancel so the polling client can detect end-of-session.
/// Not cached — every poll must reflect current state.
/// </summary>
public sealed record GetQrScanLiveQuery(int InventoryStockId, int RecentItemsTake = 20)
    : IQuery<QrScanLiveDto>,
        ITenantScoped;

public sealed record QrScanLiveDto
{
    public string StoreName { get; init; } = string.Empty;
    public int? CreatedByUserId { get; init; }
    public InventoryStockStatus? Status { get; init; }

    /// <summary>Number of Stock-kind snapshot rows (i.e. active products in the store at scan-open).</summary>
    public int TotalProducts { get; init; }

    /// <summary>Distinct product IDs that have been scanned so far.</summary>
    public int ScannedUniqueProducts { get; init; }

    public List<ParticipantSummaryDto> Participants { get; init; } = [];
    public List<QrScanItemDto> RecentItems { get; init; } = [];
}

internal sealed class GetQrScanLiveQueryHandler(
    IApplicationDbContext dbContext,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetQrScanLiveQuery, QrScanLiveDto>
{
    public async Task<Result<QrScanLiveDto>> Handle(GetQrScanLiveQuery request, CancellationToken cancellationToken)
    {
        // 1. Header — confirms scan exists (and is in current tenant via global filter).
        var header = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId && s.ScanType == InventoryScanType.QrCode)
            .Select(s => new
            {
                s.StoreName,
                s.CreatedBy,
                s.Status,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure<QrScanLiveDto>(InventoryStockErrors.ScanNotFound(request.InventoryStockId));

        // 2. Counts in a single round-trip.
        var counts = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId)
            .Select(s => new
            {
                TotalProducts = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
                ScannedUniqueProducts = s.Details.Select(d => d.ProductId).Distinct().Count(),
            })
            .FirstAsync(cancellationToken);

        // 3. Participants — via User nav prop; Mapster resolves DisplayName in a single JOIN.
        var participants = await dbContext
            .InventoryStockParticipants.AsNoTracking()
            .Where(p => p.InventoryStockId == request.InventoryStockId)
            .ProjectToType<ParticipantSummaryDto>()
            .ToListAsync(cancellationToken);

        // 4. Recent items — N most recent details (joined with Product).
        var take = request.RecentItemsTake <= 0 ? 20 : request.RecentItemsTake;
        var recentRaw = await dbContext
            .InventoryStockDetails.AsNoTracking()
            .Where(d => d.InventoryStockId == request.InventoryStockId)
            .OrderByDescending(d => d.Id)
            .Take(take)
            .Select(d => new
            {
                ProductCode = d.Product!.Code,
                ImageKey = d.Product.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
                d.Created,
                d.CreatedBy,
            })
            .ToListAsync(cancellationToken);

        // Resolve image URLs and scanner names in memory — participants already loaded, no extra round-trip.
        var recentItems = recentRaw
            .Select(r =>
            {
                var scannedByUserName = r.CreatedBy.HasValue
                    ? participants.FirstOrDefault(p => p.UserId == r.CreatedBy.Value)?.DisplayName
                    : null;
                return new QrScanItemDto(
                    r.ProductCode,
                    string.IsNullOrEmpty(r.ImageKey) ? null : cfSigningService.GetSignedImageUrls(r.ImageKey!).Small,
                    IsDuplicate: false,
                    scannedByUserName,
                    ScannedByUserId: r.CreatedBy,
                    r.Created
                );
            })
            .ToList();

        return new QrScanLiveDto
        {
            StoreName = header.StoreName,
            CreatedByUserId = header.CreatedBy,
            Status = header.Status,
            TotalProducts = counts.TotalProducts,
            ScannedUniqueProducts = counts.ScannedUniqueProducts,
            Participants = participants,
            RecentItems = recentItems,
        };
    }
}
