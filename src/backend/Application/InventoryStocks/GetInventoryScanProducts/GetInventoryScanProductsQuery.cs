using System.Diagnostics;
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

    /// <summary>Optional store filter — primarily useful for Surplus rows whose store may differ from the scan store.</summary>
    public int? StoreId { get; init; }

    /// <summary>Optional product-state filter — primarily useful for Surplus rows (Sold / Archived / Active).</summary>
    public ProductState? State { get; init; }
}

internal sealed class GetInventoryScanProductsQueryHandler(
    IApplicationDbContext dbContext,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetInventoryScanProductsQuery, PaginatedList<InventoryProductDto>>
{
    public async Task<Result<PaginatedList<InventoryProductDto>>> Handle(
        GetInventoryScanProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        var stockExists = await dbContext
            .InventoryStocks.AsNoTracking()
            .AnyAsync(s => s.Id == request.InventoryStockId, cancellationToken);

        if (!stockExists)
            return Result.Failure<PaginatedList<InventoryProductDto>>(
                InventoryStockErrors.NotFound(request.InventoryStockId)
            );

        // Single source of truth: every product view is served from the snapshot table.
        // Stock-kind rows drive Found / Missing; Surplus-kind rows drive Surplus.
        var snapshots = dbContext
            .InventoryStockProductSnapshots.AsNoTracking()
            .Where(s => s.InventoryStockId == request.InventoryStockId);

        IQueryable<InventoryStockProductSnapshot> filtered = request.ProductType switch
        {
            InventoryScanProductType.Found => FilterFoundOrMissing(snapshots, request.InventoryStockId, present: true),
            InventoryScanProductType.Missing => FilterFoundOrMissing(
                snapshots,
                request.InventoryStockId,
                present: false
            ),
            InventoryScanProductType.Surplus => snapshots.Where(s => s.Kind == SnapshotKind.Surplus),
            _ => throw new UnreachableException(),
        };

        var query = filtered
            .WhereIf(request.CategoryName, s => s.CategoryName.Contains(request.CategoryName!))
            .WhereIf(request.MetalType, s => s.MetalType == request.MetalType!.Value)
            .WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .WhereIf(request.State, s => s.State == request.State!.Value)
            .WhereIf(request.SearchTerm, s => s.Code.Contains(request.SearchTerm!))
            // Code is unique within a tenant + monotonically generated, giving deterministic
            // pagination when the caller does not specify an explicit sort.
            .OrderBy(request.OrderBy ?? "Code");

        var page = await query.ProjectToPagedAsync<InventoryProductDto>(request);
        await EnrichWithImageUrlsAsync(page.Items, cancellationToken);

        return page;
    }

    private IQueryable<InventoryStockProductSnapshot> FilterFoundOrMissing(
        IQueryable<InventoryStockProductSnapshot> snapshots,
        int inventoryStockId,
        bool present
    )
    {
        // Unknown tags (NULL ProductId) are not products — exclude them from set operations.
        var scannedIds = dbContext
            .InventoryStockDetails.Where(d => d.InventoryStockId == inventoryStockId && d.ProductId.HasValue)
            .Select(d => d.ProductId!.Value);

        return present
            ? snapshots.Where(s => s.Kind == SnapshotKind.Stock && scannedIds.Contains(s.ProductId))
            : snapshots.Where(s => s.Kind == SnapshotKind.Stock && !scannedIds.Contains(s.ProductId));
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
