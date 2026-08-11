using KuyumSmart.Application.Common.UserNames;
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
                s.CategoryName,
                s.Purity,
                s.CreatedBy,
                s.Status,
                TotalProducts = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
                // In-scope only: count distinct scanned products that are in the Stock baseline.
                // Out-of-scope reads (different store/category — no Stock snapshot) are recorded as
                // Details but excluded here so the progress bar never exceeds TotalProducts.
                ScannedUniqueProducts = s
                    .Details.Where(d =>
                        s.ProductSnapshots.Any(ps => ps.ProductId == d.ProductId && ps.Kind == SnapshotKind.Stock)
                    )
                    .Select(d => d.ProductId)
                    .Distinct()
                    .Count(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure<QrScanLiveDto>(InventoryStockErrors.ScanNotFound(request.InventoryStockId));

        // 2. Participants — IDs only; names are resolved in step 4 so a departed participant keeps theirs.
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
                // Out-of-scope read if the product has no Stock baseline snapshot in this scan.
                IsSurplus = !d.InventoryStock!.ProductSnapshots.Any(ps =>
                    ps.ProductId == d.ProductId && ps.Kind == SnapshotKind.Stock
                ),
            })
            .ToListAsync(cancellationToken);

        // 4. Names for both lists in one query. Keyed off the detail's own CreatedBy rather than the
        // participant list, so a scanner who somehow isn't a participant still gets named.
        var names = await dbContext.Users.ResolveAsync(
            [.. participants.Select(p => (int?)p.UserId), .. recentRaw.Select(r => r.CreatedBy)],
            cancellationToken
        );

        participants = participants.WithNames(names);

        var recentItems = recentRaw
            .Select(r => new QrScanItemDto(
                r.ProductCode,
                string.IsNullOrEmpty(r.ImageKey) ? null : cfSigningService.GetSignedImageUrls(r.ImageKey!).Small,
                IsDuplicate: false,
                r.IsSurplus,
                names.GetOrNull(r.CreatedBy),
                ScannedByUserId: r.CreatedBy,
                r.Created
            ))
            .ToList();

        return new QrScanLiveDto
        {
            StoreName = header.StoreName,
            CategoryName = header.CategoryName,
            Purity = header.Purity,
            CreatedBy = header.CreatedBy,
            Status = header.Status,
            TotalProducts = header.TotalProducts,
            ScannedUniqueProducts = header.ScannedUniqueProducts,
            Participants = participants,
            RecentItems = recentItems,
        };
    }
}
