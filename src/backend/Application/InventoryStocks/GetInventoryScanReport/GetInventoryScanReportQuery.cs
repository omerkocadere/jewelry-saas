using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

public sealed record GetInventoryScanReportQuery(int Id) : IQuery<InventoryScanReportDto>, ITenantScoped;

internal sealed class GetInventoryScanReportQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryScanReportQuery, InventoryScanReportDto>,
        ITenantScoped
{
    public async Task<Result<InventoryScanReportDto>> Handle(
        GetInventoryScanReportQuery request,
        CancellationToken cancellationToken
    )
    {
        // 1. Load the scan session with store info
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
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (stock is null)
            return Result.Failure<InventoryScanReportDto>(InventoryStockErrors.NotFound(request.Id));

        // 2. Load scanned product IDs from this session
        var scannedProductIdList = await dbContext
            .InventoryStockDetails.AsNoTracking()
            .Where(d => d.InventoryStockId == request.Id)
            .Select(d => d.ProductId)
            .ToListAsync(cancellationToken);

        var scannedProductIds = scannedProductIdList.ToHashSet();

        // 3. Load active products in this store (same tenant, filtered by EF global filter)
        var activeProducts = await dbContext
            .Products.AsNoTracking()
            .Where(p => p.StoreId == stock.StoreId && p.State == ProductState.Active)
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
            .ToListAsync(cancellationToken);

        var activeProductIds = activeProducts.Select(p => p.Id).ToHashSet();

        // 4. Compute the three sets
        //
        // Example: store has 100 active products, 95 were scanned.
        //   TotalActiveInStore = 100
        //   TotalScanned       =  95
        //   FoundCount         =  90  → Scanned ∩ Active : present in both system and shelf
        //   MissingCount       =  10  → Active − Scanned : in system but not scanned (potential loss)
        //   UnknownCount       =   5  → Scanned − Active : scanned but not active
        //                                                   (deleted / sold / belongs to another store)
        //   MatchPercentage    =  90% → FoundCount / TotalActiveInStore × 100

        // Found = Scanned ∩ Active
        var foundProducts = activeProducts.Where(p => scannedProductIds.Contains(p.Id)).ToList();

        // Missing = Active − Scanned
        var missingProducts = activeProducts.Where(p => !scannedProductIds.Contains(p.Id)).ToList();

        // Unknown = Scanned − Active
        // Soft-delete filter is bypassed so that physically present but deleted products are captured.
        var unknownProductIds = scannedProductIds.Except(activeProductIds).ToList();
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

        // 5. Calculate match percentage
        var totalActive = activeProducts.Count;
        var matchPercentage =
            totalActive > 0 ? Math.Min(100m, Math.Round((decimal)foundProducts.Count / totalActive * 100, 1)) : 0m;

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
                FoundCount = foundProducts.Count,
                MissingCount = missingProducts.Count,
                UnknownCount = unknownProducts.Count,
                MatchPercentage = matchPercentage,
                FoundProducts = foundProducts,
                MissingProducts = missingProducts,
                UnknownProducts = unknownProducts,
            }
        );
    }
}
