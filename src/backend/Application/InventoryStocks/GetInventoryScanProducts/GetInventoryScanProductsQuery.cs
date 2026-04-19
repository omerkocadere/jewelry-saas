using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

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
        // Check if the inventory stock with the given ID exists before proceeding
        var stockExists = await dbContext
            .InventoryStocks.AsNoTracking()
            .AnyAsync(s => s.Id == request.InventoryStockId, cancellationToken);

        if (!stockExists)
            return Result.Failure<PaginatedList<InventoryProductDto>>(
                InventoryStockErrors.NotFound(request.InventoryStockId)
            );

        // Get all product IDs that were scanned in this inventory stock
        var scannedIds = dbContext
            .InventoryStockDetails.Where(d => d.InventoryStockId == request.InventoryStockId)
            .Select(d => d.ProductId);

        var query = request.ProductType switch
        {
            InventoryScanProductType.Found => SnapshotQuery(request, scannedIds, matchScanned: true),
            InventoryScanProductType.Missing => SnapshotQuery(request, scannedIds, matchScanned: false),
            InventoryScanProductType.Surplus => SurplusQuery(request, scannedIds),
            _ => throw new UnreachableException(),
        };

        var page = await query.PageByAsync(request);
        await EnrichWithImageUrlsAsync(page.Items, cancellationToken);

        return page;
    }

    // Shared by Found and Missing — matchScanned toggles intersection vs set-difference.
    private IQueryable<InventoryProductDto> SnapshotQuery(
        GetInventoryScanProductsQuery request,
        IQueryable<int> scannedIds,
        bool matchScanned
    ) =>
        dbContext
            .InventoryStockProductSnapshots.AsNoTracking()
            .Where(s => s.InventoryStockId == request.InventoryStockId)
            .WhereIf(matchScanned, s => scannedIds.Contains(s.ProductId))
            .WhereIf(!matchScanned, s => !scannedIds.Contains(s.ProductId))
            .WhereIf(request.CategoryName, s => s.CategoryName.Contains(request.CategoryName!))
            .WhereIf(request.MetalType, s => s.MetalType == request.MetalType!.Value)
            .WhereIf(request.SearchTerm, s => s.Code.Contains(request.SearchTerm!))
            .OrderBy(request.OrderBy)
            .ProjectToType<InventoryProductDto>();

    // Surplus: scanned products absent from the snapshot (live Products table).
    // Explicit Select required — Category.Name is a navigation property, not a flat column.
    private IQueryable<InventoryProductDto> SurplusQuery(
        GetInventoryScanProductsQuery request,
        IQueryable<int> scannedIds
    )
    {
        var snapshotIds = dbContext
            .InventoryStockProductSnapshots.Where(s => s.InventoryStockId == request.InventoryStockId)
            .Select(s => s.ProductId);

        return dbContext
            .Products.AsNoTracking()
            .WithDeleted()
            .Where(p => scannedIds.Contains(p.Id) && !snapshotIds.Contains(p.Id))
            .WhereIf(request.CategoryName, p => p.Category!.Name.Contains(request.CategoryName!))
            .WhereIf(request.MetalType, p => p.MetalType == request.MetalType!.Value)
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
            .OrderBy(request.OrderBy?.Replace("categoryName", "Category.Name", StringComparison.OrdinalIgnoreCase))
            .Select(p => new InventoryProductDto
            {
                Id = p.Id,
                Code = p.Code,
                ShortCode = p.ShortCode,
                CategoryName = p.Category!.Name,
                MetalType = p.MetalType,
                Purity = p.Purity,
                GrossWeight = p.GrossWeight,
                NetWeight = p.NetWeight,
            });
    }

    private async Task EnrichWithImageUrlsAsync(
        IReadOnlyCollection<InventoryProductDto> items,
        CancellationToken cancellationToken
    )
    {
        if (items.Count == 0)
            return;

        var productIds = items.Select(p => p.Id).ToList();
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

        foreach (var dto in items)
        {
            if (imageKeys.TryGetValue(dto.Id, out var key) && !string.IsNullOrEmpty(key))
                dto.MainImageUrl = cfSigningService.GetSignedImageUrls(key).Small;
        }
    }
}
