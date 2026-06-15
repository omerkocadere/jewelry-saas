using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.StartQrScan;

/// <summary>
/// Opens a new QR-scan inventory session for a store: creates the <see cref="InventoryStock"/>
/// row, the Stock baseline snapshots for every active product in the store, and registers the
/// current user as the first participant. Atomic — all-or-nothing via DB transaction.
/// </summary>
public sealed record StartQrScanCommand(int StoreId, string? Notes = null)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.InventoryStocks];
}

internal sealed class StartQrScanCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<StartQrScanCommand, int>
{
    public async Task<Result<int>> Handle(StartQrScanCommand request, CancellationToken cancellationToken)
    {
        // 1. Verify store exists in tenant (global tenant filter applies).
        //    Only the name is needed downstream (header + snapshot rows); Id is request.StoreId.
        var storeName = await dbContext
            .Stores.Where(s => s.Id == request.StoreId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (storeName is null)
            return Result.Failure<int>(InventoryStockErrors.StartStoreNotFound);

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

        // Retry-on-failure is enabled, so the manual transaction must run through the execution
        // strategy as a single retriable unit. All work here is DB-only (no external side effects),
        // so a transient-failure replay is safe.
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            // Start each retry attempt from clean state — drops any entities staged by a failed prior
            // attempt so a transient-failure replay can't double-insert. Safe here: the reads above use
            // projections (untracked), and everything written is built inside this delegate.
            dbContext.ChangeTracker.Clear();

            await using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            // 3. Create the scan header. TenantId stamped by interceptor.
            var scan = new InventoryStock
            {
                StoreId = request.StoreId,
                StoreName = storeName,
                ScanType = InventoryScanType.QrCode,
                Status = InventoryStockStatus.Open,
                Notes = request.Notes,
            };
            dbContext.InventoryStocks.Add(scan);
            await dbContext.SaveChangesAsync(cancellationToken); // assigns scan.Id

            // 4. Bulk-insert Stock baseline snapshots via a single INSERT...SELECT.
            //    Bypasses EF change tracking entirely — no C# objects allocated, one DB roundtrip
            //    regardless of product count (vs ~N/42 roundtrips with AddRange for large stores).
            //    Raw SQL is required because EF Core has no built-in INSERT...SELECT API.
            //    NOTE: Global query filters don't apply to raw SQL — IsDeleted filter is explicit.
            await dbContext.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO InventoryStockProductSnapshots
                    (InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
                     MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose, ImageKey)
                SELECT
                    {scan.Id}, p.Id, p.StoreId, {storeName}, {(int)SnapshotKind.Stock},
                    p.Code, p.CustomBarcode, p.ShortCode, p.CategoryId, COALESCE(c.Name, ''),
                    COALESCE(p.MetalType, 0), COALESCE(p.Purity, 0),
                    p.GrossWeight, p.NetWeight, {(int)ProductState.Active}, NULL,
                    (SELECT TOP 1 pi.[ImageKey] FROM ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM Products p
                LEFT JOIN Categories c ON c.Id = p.CategoryId
                WHERE p.StoreId = {request.StoreId}
                  AND p.State = {(int)ProductState.Active}
                  AND p.IsDeleted = 0
                """,
                cancellationToken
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

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success(scan.Id);
        });
    }
}
