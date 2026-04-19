using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

/// <summary>
/// Returns a paginated list of products for a specific inventory scan report,
/// filtered by product type (Found, Missing, Surplus).
/// </summary>
public sealed record GetInventoryScanProductsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryProductDto>>,
        ITenantScoped
{
    public int InventoryStockId { get; init; }
    public InventoryScanProductType ProductType { get; init; }
    public string? CategoryName { get; init; }
    public MetalType? MetalType { get; init; }
}

internal sealed class GetInventoryScanProductsQueryHandler(
    IApplicationDbContext dbContext,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetInventoryScanProductsQuery, PaginatedList<InventoryProductDto>>, ITenantScoped
{
    public async Task<Result<PaginatedList<InventoryProductDto>>> Handle(
        GetInventoryScanProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Verify the scan session exists
        var stockExists = await dbContext
            .InventoryStocks.AsNoTracking()
            .AnyAsync(s => s.Id == request.InventoryStockId, cancellationToken);

        if (!stockExists)
            return Result.Failure<PaginatedList<InventoryProductDto>>(
                InventoryStockErrors.NotFound(request.InventoryStockId)
            );

        // IQueryable subqueries — set algebra stays in SQL, never materialized in memory
        var scannedProductIds = dbContext
            .InventoryStockDetails.Where(d => d.InventoryStockId == request.InventoryStockId)
            .Select(d => d.ProductId);

        var snapshotProductIds = dbContext
            .InventoryStockProductSnapshots.Where(s => s.InventoryStockId == request.InventoryStockId)
            .Select(s => s.ProductId);

        // For Found and Missing: query from snapshots (historically accurate).
        // For Surplus: query from Products (no snapshot exists).
        IQueryable<InventoryProductDto> query;

        switch (request.ProductType)
        {
            case InventoryScanProductType.Found:
                // Snapshot products that were also scanned.
                // ProjectToType cannot be used here because InventoryStockProductSnapshot.ProductId
                // does not map to InventoryProductDto.Id by convention, causing Id=0 and broken image lookups.
                // MetalType is stored as int (0=Gold, 1=Silver) — explicit ternary translates to CASE WHEN in SQL.
                query = dbContext
                    .InventoryStockProductSnapshots.AsNoTracking()
                    .Where(s => s.InventoryStockId == request.InventoryStockId)
                    .Where(s => scannedProductIds.Contains(s.ProductId))
                    .WhereIf(request.CategoryName, s => s.CategoryName.Contains(request.CategoryName!))
                    .WhereIf(request.MetalType, s => s.MetalType == (int)request.MetalType!.Value)
                    .WhereIf(request.SearchTerm, s => s.Code.Contains(request.SearchTerm!))
                    .OrderBy(request.OrderBy ?? "Code asc")
                    .Select(s => new InventoryProductDto
                    {
                        Id = s.ProductId,
                        Code = s.Code,
                        ShortCode = s.ShortCode,
                        CategoryName = s.CategoryName,
                        MetalType = s.MetalType == 0 ? "Gold" : "Silver",
                        Purity = s.Purity == 0 ? string.Empty : s.Purity.ToString(),
                        GrossWeight = s.GrossWeight,
                        NetWeight = s.NetWeight,
                    });
                break;

            case InventoryScanProductType.Missing:
                // Snapshot products that were NOT scanned. Same projection rationale as Found above.
                query = dbContext
                    .InventoryStockProductSnapshots.AsNoTracking()
                    .Where(s => s.InventoryStockId == request.InventoryStockId)
                    .Where(s => !scannedProductIds.Contains(s.ProductId))
                    .WhereIf(request.CategoryName, s => s.CategoryName.Contains(request.CategoryName!))
                    .WhereIf(request.MetalType, s => s.MetalType == (int)request.MetalType!.Value)
                    .WhereIf(request.SearchTerm, s => s.Code.Contains(request.SearchTerm!))
                    .OrderBy(request.OrderBy ?? "Code asc")
                    .Select(s => new InventoryProductDto
                    {
                        Id = s.ProductId,
                        Code = s.Code,
                        ShortCode = s.ShortCode,
                        CategoryName = s.CategoryName,
                        MetalType = s.MetalType == 0 ? "Gold" : "Silver",
                        Purity = s.Purity == 0 ? string.Empty : s.Purity.ToString(),
                        GrossWeight = s.GrossWeight,
                        NetWeight = s.NetWeight,
                    });
                break;

            case InventoryScanProductType.Surplus:
                // Scanned products that were NOT in the snapshot.
                // Comes from the live Products table — uses explicit Select so CategoryName (navigation)
                // and MetalType string format are consistent with the snapshot cases above.
                query = dbContext
                    .Products.AsNoTracking()
                    .WithDeleted()
                    .Where(p => scannedProductIds.Contains(p.Id))
                    .Where(p => !snapshotProductIds.Contains(p.Id))
                    .WhereIf(request.CategoryName, p => p.Category!.Name.Contains(request.CategoryName!))
                    .WhereIf(request.MetalType, p => p.MetalType == request.MetalType!.Value)
                    .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
                    .OrderBy(request.OrderBy ?? "Code asc")
                    .Select(p => new InventoryProductDto
                    {
                        Id = p.Id,
                        Code = p.Code,
                        ShortCode = p.ShortCode,
                        CategoryName = p.Category!.Name,
                        MetalType = p.MetalType == MetalType.Gold ? "Gold" : "Silver",
                        Purity = ((int)p.Purity) == 0 ? string.Empty : ((int)p.Purity).ToString(),
                        GrossWeight = p.GrossWeight,
                        NetWeight = p.NetWeight,
                    });
                break;

            default:
                return Result.Failure<PaginatedList<InventoryProductDto>>(InventoryStockErrors.InvalidProductType);
        }

        var page = await query.ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        // Enrich with signed thumbnail URLs
        if (page.Items.Count > 0)
        {
            var productIds = page.Items.Select(p => p.Id).ToList();
            var imageKeys = await dbContext
                .Products.AsNoTracking()
                .WithDeleted()
                .Where(p => productIds.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    ImageKey = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
                })
                .ToDictionaryAsync(x => x.Id, x => x.ImageKey, cancellationToken);

            foreach (var dto in page.Items)
            {
                if (imageKeys.TryGetValue(dto.Id, out var key) && !string.IsNullOrEmpty(key))
                    dto.MainImageUrl = cfSigningService.GetSignedImageUrls(key).Small;
            }
        }

        return page;
    }
}
