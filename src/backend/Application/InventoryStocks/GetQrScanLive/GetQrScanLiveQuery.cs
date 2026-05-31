using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetQrScanLive;

/// <summary>
/// Fetches the current live state of a QR-scan session.
/// Used internally by <c>StreamQrScanEvents</c> to produce the SSE <c>initial-state</c> payload.
/// Not cached — every call must reflect current state.
/// </summary>
public sealed record GetQrScanLiveQuery(int InventoryStockId, int RecentItemsTake = 20)
    : IQuery<QrScanLiveDto>,
        ITenantScoped;

internal sealed class GetQrScanLiveQueryHandler(
    IApplicationDbContext dbContext,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetQrScanLiveQuery, QrScanLiveDto>
{
    public async Task<Result<QrScanLiveDto>> Handle(GetQrScanLiveQuery request, CancellationToken cancellationToken)
    {
        // 1. Header — confirms scan exists and fetches counts in the same round-trip.
        var header = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId && s.ScanType == InventoryScanType.QrCode)
            .Select(s => new
            {
                s.StoreName,
                s.CreatedBy,
                s.Status,
                TotalProducts = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
                ScannedUniqueProducts = s.Details.Select(d => d.ProductId).Distinct().Count(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure<QrScanLiveDto>(InventoryStockErrors.ScanNotFound(request.InventoryStockId));

        // 2. Participants — single JOIN to AspNetUsers; display name resolved by Mapster config in SQL.
        var participants = await dbContext
            .InventoryStockParticipants.AsNoTracking()
            .Where(p => p.InventoryStockId == request.InventoryStockId)
            .ProjectToType<ParticipantSummaryDto>()
            .ToListAsync(cancellationToken);

        // 3. Recent items — N most recent details (joined with Product).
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
            CreatedBy = header.CreatedBy,
            Status = header.Status,
            TotalProducts = header.TotalProducts,
            ScannedUniqueProducts = header.ScannedUniqueProducts,
            Participants = participants,
            RecentItems = recentItems,
        };
    }
}
