using System.Diagnostics;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;

public sealed record GetInventoryScanProductsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryProductDto>>,
        ITenantScoped
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(
        "code",
        "categoryName",
        "storeName",
        "grossWeight",
        "netWeight",
        "state"
    );

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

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
    ICurrentUser currentUser,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetInventoryScanProductsQuery, PaginatedList<InventoryProductDto>>
{
    public async Task<Result<PaginatedList<InventoryProductDto>>> Handle(
        GetInventoryScanProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Asked before the rows, not after: the snapshots carry no store rule of their own, so another
        // branch's scan id would otherwise read back that branch's codes, weights and missing pieces.
        // A scan the caller may not open answers exactly as one that does not exist.
        if (
            !await dbContext
                .InventoryStocks.Accessible(currentUser)
                .AnyAsync(s => s.Id == request.InventoryStockId, cancellationToken)
        )
            return Result.Failure<PaginatedList<InventoryProductDto>>(
                InventoryStockErrors.NotFound(request.InventoryStockId)
            );

        var page = await BuildQuery(request).PageByAsync(request, cancellationToken);

        var names = await dbContext.Users.ResolveAsync(page.Items.Select(i => i.ScannedByUserId), cancellationToken);

        foreach (var item in page.Items)
        {
            item.MainImageUrl = item.ImageKey is null ? null : cfSigningService.GetSignedImageUrls(item.ImageKey).Small;
            item.ScannedBy = names.GetOrNull(item.ScannedByUserId);
        }

        return page;
    }

    private IQueryable<InventoryProductDto> BuildQuery(GetInventoryScanProductsQuery r)
    {
        var snapshots = dbContext
            .InventoryStockProductSnapshots.AsNoTracking()
            .Where(s => s.InventoryStockId == r.InventoryStockId);

        IQueryable<InventoryStockProductSnapshot> filtered = r.ProductType switch
        {
            InventoryScanProductType.Found => FilterFoundOrMissing(snapshots, r.InventoryStockId, present: true),
            InventoryScanProductType.Missing => FilterFoundOrMissing(snapshots, r.InventoryStockId, present: false),
            InventoryScanProductType.Surplus => snapshots.Where(s => s.Kind == SnapshotKind.Surplus),
            InventoryScanProductType.StateChanged => snapshots.Where(s =>
                s.Kind == SnapshotKind.Stock && s.StateAtClose != null && s.StateAtClose != ProductState.Active
            ),
            _ => throw new UnreachableException(),
        };

        var details = dbContext
            .InventoryStockDetails.AsNoTracking()
            .Where(d => d.InventoryStockId == r.InventoryStockId);

        // One row a product — the snapshot's key and the detail's are both (scan, product) — and the row
        // carries no id of its own, so the product's is what ends the sort.
        return (
            from s in filtered
                .WhereIf(r.CategoryName, s => s.CategoryName.Contains(r.CategoryName!))
                .WhereIf(r.MetalType, s => s.MetalType == r.MetalType!.Value)
                .WhereIf(r.StoreId, s => s.StoreId == r.StoreId!.Value)
                .WhereIf(r.State, s => s.State == r.State!.Value)
                .WhereIf(r.SearchTerm, s => s.Code.Contains(r.SearchTerm!))
            join d in details on s.ProductId equals d.ProductId into dg
            from d in dg.DefaultIfEmpty()
            select new InventoryProductDto
            {
                ProductId = s.ProductId,
                Code = s.Code,
                ShortCode = s.ShortCode,
                CategoryName = s.CategoryName,
                MetalType = s.MetalType,
                Purity = s.Purity,
                GrossWeight = s.GrossWeight,
                NetWeight = s.NetWeight,
                StoreId = s.StoreId,
                StoreName = s.StoreName,
                State = s.State,
                ImageKey = s.ImageKey,
                ScannedAt = (DateTimeOffset?)d.Created,
                // ID only — the name is resolved in Handle. The JOIN that used to live here read the
                // user rows through their soft-delete query filter, so the column went blank as soon
                // as the scanner left. Note ScannedBy is therefore no longer sortable in SQL; the
                // report template does not offer it as a sort column.
                ScannedByUserId = d.CreatedBy,
            }
        ).OrderBy(r.OrderBy ?? "code", GetInventoryScanProductsQuery.Sorts, nameof(InventoryProductDto.ProductId));
    }

    private IQueryable<InventoryStockProductSnapshot> FilterFoundOrMissing(
        IQueryable<InventoryStockProductSnapshot> snapshots,
        int inventoryStockId,
        bool present
    )
    {
        // Unknown tags (NULL ProductId) can no longer exist — SP uses INNER JOIN to discard unresolvable EPCs.
        var scannedIds = dbContext
            .InventoryStockDetails.Where(d => d.InventoryStockId == inventoryStockId)
            .Select(d => d.ProductId);

        // Race-condition handling: exclude Stock rows whose state transitioned during the scan
        // window. Those belong to the StateChanged bucket, not Found/Missing.
        return present
            ? snapshots.Where(s =>
                s.Kind == SnapshotKind.Stock
                && (s.StateAtClose == null || s.StateAtClose == ProductState.Active)
                && scannedIds.Contains(s.ProductId)
            )
            : snapshots.Where(s =>
                s.Kind == SnapshotKind.Stock
                && (s.StateAtClose == null || s.StateAtClose == ProductState.Active)
                && !scannedIds.Contains(s.ProductId)
            );
    }
}
