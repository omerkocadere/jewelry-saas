using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryScanReportDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(
    IApplicationDbContext dbContext,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetInventoryScanReportQuery, InventoryScanReportDto>, ITenantScoped
{
    public async Task<Result<InventoryScanReportDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        // 1. Load the scan session with store info and snapshot summary counts
        var stock = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.Id)
            .Select(s => new
            {
                s.Id,
                s.TenantId,
                s.StoreId,
                StoreName = s.Store!.Name,
                s.Notes,
                s.Created,
                s.TotalActiveInStore,
                s.FoundCount,
                s.MissingCount,
                s.UnknownCount,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (stock is null)
            return Result.Failure<InventoryScanReportDto>(InventoryStockErrors.NotFound(request.Id));

        // 2. Load scanned product IDs from this session
        var scannedProductIds = (
            await dbContext
                .InventoryStockDetails.AsNoTracking()
                .Where(d => d.InventoryStockId == request.Id)
                .Select(d => d.ProductId)
                .ToListAsync(cancellationToken)
        ).ToHashSet();

        // 3. Load the snapshot of active products at scan time.
        //    This is the historically-accurate set — not affected by post-scan product changes.
        var snapshotProducts = await dbContext
            .InventoryStockProductSnapshots.AsNoTracking()
            .Where(s => s.InventoryStockId == request.Id)
            .Select(s => new InventoryProductDto
            {
                Id = s.ProductId,
                Code = s.Code,
                CustomBarcode = s.CustomBarcode,
                ShortCode = s.ShortCode,
                CategoryName = s.CategoryName,
                MetalType = ((MetalType)s.MetalType).ToString(),
                Purity = ((Karat)s.Purity).ToString(),
                GrossWeight = s.GrossWeight,
                NetWeight = s.NetWeight,
            })
            .ToListAsync(cancellationToken);

        var snapshotProductIds = snapshotProducts.Select(p => p.Id).ToHashSet();

        // 4. Compute the three sets from snapshots
        //
        //   Found   = Scanned ∩ Snapshot  → product was in store AND got scanned
        //   Missing = Snapshot − Scanned  → product was in store but NOT scanned (potential loss)
        //   Unknown = Scanned − Snapshot  → scanned but not in active snapshot
        //                                   (sold/deleted/another store before scan was saved)

        var foundProducts = snapshotProducts.Where(p => scannedProductIds.Contains(p.Id)).ToList();
        var missingProducts = snapshotProducts.Where(p => !scannedProductIds.Contains(p.Id)).ToList();

        // Unknown products were not in the active snapshot — fetch current details for display
        var unknownProductIds = scannedProductIds.Except(snapshotProductIds).ToList();
        var unknownProducts =
            unknownProductIds.Count > 0
                ? await dbContext
                    .Products.AsNoTracking()
                    .IgnoreQueryFilters(["SoftDelete"])
                    .Where(p => p.TenantId == stock.TenantId && unknownProductIds.Contains(p.Id))
                    .Select(p => new InventoryProductDto
                    {
                        Id = p.Id,
                        Code = p.Code,
                        CustomBarcode = p.CustomBarcode,
                        ShortCode = p.ShortCode,
                        CategoryName = p.Category!.Name,
                        MetalType = p.MetalType.ToString(),
                        Purity = p.Purity.ToString(),
                        GrossWeight = p.GrossWeight,
                        NetWeight = p.NetWeight,
                    })
                    .ToListAsync(cancellationToken)
                : [];

        // 5. Enrich all three product lists with signed thumbnail URLs.
        //    Snapshots don't store image keys, so we fetch the current main image from Products.
        var allProductIds = snapshotProducts.Select(p => p.Id).Union(unknownProductIds).ToList();

        if (allProductIds.Count > 0)
        {
            var imageKeys = await dbContext
                .Products.AsNoTracking()
                .IgnoreQueryFilters(["SoftDelete"])
                .Where(p => allProductIds.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    ImageKey = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
                })
                .ToDictionaryAsync(x => x.Id, x => x.ImageKey, cancellationToken);

            foreach (var dto in snapshotProducts.Concat(unknownProducts))
            {
                if (imageKeys.TryGetValue(dto.Id, out var key) && !string.IsNullOrEmpty(key))
                    dto.MainImageUrl = cfSigningService.GetSignedImageUrls(key).Small;
            }
        }

        // 6. Use snapshot summary counts where available (new records).
        //    Fall back to computed counts for old records that predate the snapshot feature.
        var totalActive = stock.TotalActiveInStore ?? snapshotProducts.Count;
        var foundCount = stock.FoundCount ?? foundProducts.Count;
        var missingCount = stock.MissingCount ?? missingProducts.Count;
        var unknownCount = stock.UnknownCount ?? unknownProducts.Count;
        var matchPercentage =
            totalActive > 0 ? Math.Min(100m, Math.Round((decimal)foundCount / totalActive * 100, 1)) : 0m;

        return Result.Success(
            new InventoryScanReportDto
            {
                Id = stock.Id,
                StoreName = stock.StoreName,
                StoreId = stock.StoreId,
                Notes = stock.Notes,
                Created = stock.Created,
                TotalActiveInStore = totalActive,
                TotalScanned = scannedProductIds.Count,
                FoundCount = foundCount,
                MissingCount = missingCount,
                UnknownCount = unknownCount,
                MatchPercentage = matchPercentage,
                FoundProducts = foundProducts,
                MissingProducts = missingProducts,
                UnknownProducts = unknownProducts,
            }
        );
    }
}
