using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.StartQrScan;

/// <summary>
/// Opens a new QR-scan inventory session for a store: creates the <see cref="InventoryStock"/>
/// row, the Stock baseline snapshots for the products in scope, and registers the current user
/// as the first participant. Atomic — all-or-nothing via DB transaction.
/// <para>
/// <paramref name="CategoryId"/> and <paramref name="Purity"/> are independent optional scopes:
/// <c>null</c> means "all". Both set → intersection (only that category AND that karat). Purity is
/// gold-only (validated). (RFID mirrors these via the device SP.)
/// </para>
/// </summary>
/// <remarks>No <c>ICacheInvalidating</c>: an open scan session is live data that nothing caches
/// (GetQrScanLive et al. read straight through) — no cached read to invalidate. Only FinalizeQrScan
/// refreshes a cache (the tenant report).</remarks>
public sealed record StartQrScanCommand(int StoreId, int? CategoryId = null, Karat? Purity = null, string? Notes = null)
    : ICommand<int>,
        ITenantScoped;

internal sealed class StartQrScanCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<StartQrScanCommand, int>
{
    public async Task<Result<int>> Handle(StartQrScanCommand request, CancellationToken cancellationToken)
    {
        // 0. A stock officer counts their own store. The tenant filter does not narrow to a store, so
        //    without this an officer of one branch opens a count of another's shelves — and, as its
        //    first participant, reads every code and weight in it.
        if (!currentUser.MayCount(request.StoreId))
            return Result.Failure<int>(InventoryStockErrors.StartStoreForbidden);

        // 1. Verify store exists in tenant (global tenant filter applies).
        //    Only the name is needed downstream (header + snapshot rows); Id is request.StoreId.
        var storeName = await dbContext
            .Stores.Where(s => s.Id == request.StoreId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (storeName is null)
            return Result.Failure<int>(InventoryStockErrors.StartStoreNotFound);

        // 1b. If a category scope was requested, resolve (and validate) its name.
        //     The name is frozen onto the scan header so reports survive category rename/delete.
        string? categoryName = null;
        if (request.CategoryId is { } categoryId)
        {
            categoryName = await dbContext
                .Categories.Where(c => c.Id == categoryId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(cancellationToken);
            if (categoryName is null)
                return Result.Failure<int>(InventoryStockErrors.StartCategoryNotFound);
        }

        // 2. Ensure no existing open QR scan for this store.
        var hasOpen = await dbContext.InventoryStocks.AnyAsync(
            s =>
                s.StoreId == request.StoreId
                && s.ScanType == InventoryScanType.QrCode
                && s.Status == InventoryStockStatus.Open,
            cancellationToken
        );
        if (hasOpen)
            return Result.Failure<int>(InventoryStockErrors.StoreHasActiveQrScan);

        // All work here is DB-only (no external side effects), so a transient-failure replay
        // (handled by the execution strategy inside ExecuteInTransactionAsync) is safe.
        return await dbContext.ExecuteInTransactionAsync<int>(
            async ct =>
            {
                // 3. Create the scan header. TenantId is the data scope's, stamped when it is added.
                var scan = new InventoryStock
                {
                    StoreId = request.StoreId,
                    StoreName = storeName,
                    CategoryId = request.CategoryId,
                    CategoryName = categoryName,
                    Purity = request.Purity,
                    ScanType = InventoryScanType.QrCode,
                    Status = InventoryStockStatus.Open,
                    Notes = request.Notes,
                };
                dbContext.InventoryStocks.Add(scan);
                await dbContext.SaveChangesAsync(ct); // assigns scan.Id

                // 4. Bulk-insert Stock baseline snapshots via a single INSERT...SELECT.
                //    Bypasses EF change tracking entirely — no C# objects allocated, one DB roundtrip
                //    regardless of product count (vs ~N/42 roundtrips with AddRange for large stores).
                //    Raw SQL is required because EF Core has no built-in INSERT...SELECT API.
                //    NOTE: Global query filters don't apply to raw SQL — IsDeleted filter is explicit, and so is
                //    the scan's tenant: the rows are written under it and held to the scan by it, and the pieces are
                //    read under it, which seeks (TenantId, StoreId).
                await dbContext.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO InventoryStockProductSnapshots
                        (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                         Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
                         MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose, ImageKey)
                    SELECT
                        {scan.TenantId}, {scan.Id}, p.Id, p.StoreId, {storeName}, {(int)SnapshotKind.Stock},
                        p.Code, p.CustomBarcode, p.ShortCode, p.CategoryId, COALESCE(c.Name, ''),
                        COALESCE(p.MetalType, 0), COALESCE(p.Purity, 0),
                        p.GrossWeight, p.NetWeight, {(int)ProductState.Active}, NULL,
                        (SELECT TOP 1 pi.[ImageKey] FROM ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                    FROM Products p
                    LEFT JOIN Categories c ON c.Id = p.CategoryId
                    WHERE p.TenantId = {scan.TenantId}
                      AND p.StoreId = {request.StoreId}
                      AND p.State = {(int)ProductState.Active}
                      AND p.IsDeleted = 0
                      AND ({request.CategoryId} IS NULL OR p.CategoryId = {request.CategoryId})
                      AND ({(int?)request.Purity} IS NULL OR p.Purity = {(int?)request.Purity})
                    """,
                    ct
                );

                // 5. First participant — the creator.
                dbContext.InventoryStockParticipants.Add(
                    new InventoryStockParticipant
                    {
                        InventoryStockId = scan.Id,
                        UserId = currentUser.UserId!.Value,
                        JoinedAt = DateTimeOffset.UtcNow,
                        ScansCount = 0,
                    }
                );

                await dbContext.SaveChangesAsync(ct);

                return Result.Success(scan.Id);
            },
            cancellationToken
        );
    }
}
