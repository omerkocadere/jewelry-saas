using System.Text.Json;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.InventoryStocks.FinalizeQrScan;

/// <summary>
/// Closes a QR scan session: captures StateAtClose for every Stock snapshot, computes
/// Found / Missing / Surplus / StateChanged buckets, materialises Surplus snapshot rows,
/// and writes summary counts + weights to the scan header.
/// </summary>
public sealed record FinalizeQrScanCommand(int InventoryStockId)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating,
        IRequiresModule
{
    // Closing a scan produces Found/Missing/Surplus counts that feed the tenant report — refresh that cache.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];

    TenantModules IRequiresModule.RequiredModule => TenantModules.Rfid;
}

internal sealed class FinalizeQrScanCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IQrScanEventBus eventBus
) : ICommandHandler<FinalizeQrScanCommand>
{
    public async Task<Result> Handle(FinalizeQrScanCommand request, CancellationToken cancellationToken)
    {
        // 1. Load scan for validation — AsNoTracking: SQL handles all mutations, no EF tracking needed.
        var scan = await dbContext
            .InventoryStocks.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.InventoryStockId, cancellationToken);

        var validationError = scan switch
        {
            null => InventoryStockErrors.NotFound(request.InventoryStockId),
            { ScanType: not InventoryScanType.QrCode } => InventoryStockErrors.NotAQrScan,
            { Status: not InventoryStockStatus.Open } => InventoryStockErrors.ScanNotOpen,
            _ => null,
        };
        if (validationError is not null)
            return Result.Failure(validationError);

        // 2. Authorization — TenantAdmin OR session owner.
        if (!currentUser.IsTenantAdmin && scan!.CreatedBy != currentUser.UserId)
            return Result.Failure(InventoryStockErrors.CannotFinalizeNotOwnerOrAdmin);

        var scanId = request.InventoryStockId;
        var tenantId = currentUser.TenantId!.Value;
        var userId = currentUser.UserId;

        // 3. Finalize via stored procedure — self-contained transaction, mirrors RFID_InsInventoryStock pattern.
        await dbContext.Database.ExecuteSqlAsync(
            $"EXEC QR_FinalizeInventoryStock {scanId}, {tenantId}, {userId}",
            cancellationToken
        );

        eventBus.Publish(
            request.InventoryStockId,
            new QrScanBusEvent(
                SseEventTypes.StatusChanged,
                JsonSerializer.Serialize(new { status = "Closed" }, JsonSerializerOptions.Web)
            )
        );
        eventBus.Close(request.InventoryStockId);

        return Result.Success();
    }
}
