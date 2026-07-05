using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.CancelQrScan;

/// <summary>
/// Cancels an open QR-scan session without computing Found/Missing/Surplus.
/// Snapshots and details remain for audit. Authorisation: TenantAdmin OR session owner.
/// </summary>
/// <remarks>No <c>ICacheInvalidating</c>: a cancelled scan produces no Found/Missing/Surplus results, so it
/// feeds no cached report — and live scan reads are uncached. Nothing to invalidate (contrast FinalizeQrScan
/// → TenantReport).</remarks>
public sealed record CancelQrScanCommand(int InventoryStockId) : ICommand, ITenantScoped;

internal sealed class CancelQrScanCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IQrScanEventBus eventBus
) : ICommandHandler<CancelQrScanCommand>
{
    public async Task<Result> Handle(CancelQrScanCommand request, CancellationToken cancellationToken)
    {
        var scan = await dbContext.InventoryStocks.FirstOrDefaultAsync(
            s => s.Id == request.InventoryStockId,
            cancellationToken
        );

        if (scan is null)
            return Result.Failure(InventoryStockErrors.NotFound(request.InventoryStockId));

        if (scan.ScanType != InventoryScanType.QrCode)
            return Result.Failure(InventoryStockErrors.NotAQrScan);

        if (scan.Status != InventoryStockStatus.Open)
            return Result.Failure(InventoryStockErrors.ScanNotOpen);

        if (!currentUser.IsTenantAdmin && scan.CreatedBy != currentUser.UserId)
            return Result.Failure(InventoryStockErrors.CannotCancelNotOwnerOrAdmin);

        scan.Status = InventoryStockStatus.Canceled;
        scan.ClosedAt = DateTimeOffset.UtcNow;
        scan.AutoCanceled = false;
        scan.CanceledReason = CancelReason.ManualUserAction;

        await dbContext.SaveChangesAsync(cancellationToken);

        eventBus.Publish(
            request.InventoryStockId,
            new QrScanBusEvent(
                SseEventTypes.StatusChanged,
                JsonSerializer.Serialize(new { status = "Canceled" }, JsonSerializerOptions.Web)
            )
        );
        eventBus.Close(request.InventoryStockId);

        return Result.Success();
    }
}
