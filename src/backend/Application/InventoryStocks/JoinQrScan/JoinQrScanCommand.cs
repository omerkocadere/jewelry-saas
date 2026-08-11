using System.Text.Json;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.InventoryStocks.JoinQrScan;

/// <summary>
/// Adds the current user as a participant in an open QR-scan session.
/// Idempotent — re-joining is a no-op (returns success).
/// </summary>
/// <remarks>No <c>ICacheInvalidating</c>: joining a live scan session changes no cached read (scan reads are
/// uncached, live).</remarks>
public sealed record JoinQrScanCommand(int InventoryStockId) : ICommand, ITenantScoped, IRequiresModule
{
    TenantModules IRequiresModule.RequiredModule => TenantModules.Rfid;
}

internal sealed class JoinQrScanCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IQrScanEventBus eventBus
) : ICommandHandler<JoinQrScanCommand>
{
    public async Task<Result> Handle(JoinQrScanCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;

        var scan = await dbContext
            .InventoryStocks.Where(s => s.Id == request.InventoryStockId)
            .Select(s => new
            {
                s.Id,
                s.ScanType,
                s.Status,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (scan is null)
            return Result.Failure(InventoryStockErrors.NotFound(request.InventoryStockId));

        if (scan.ScanType != InventoryScanType.QrCode)
            return Result.Failure(InventoryStockErrors.NotAQrScan);

        if (scan.Status != InventoryStockStatus.Open)
            return Result.Failure(InventoryStockErrors.ScanNotOpen);

        var alreadyJoined = await dbContext.InventoryStockParticipants.AnyAsync(
            p => p.InventoryStockId == request.InventoryStockId && p.UserId == userId,
            cancellationToken
        );

        if (alreadyJoined)
            return Result.Success();

        dbContext.InventoryStockParticipants.Add(
            new InventoryStockParticipant
            {
                InventoryStockId = request.InventoryStockId,
                UserId = userId,
                JoinedAt = DateTimeOffset.UtcNow,
                ScansCount = 0,
            }
        );

        await dbContext.SaveChangesAsync(cancellationToken);

        var displayName = UserNameExtensions.Format(
            currentUser.FirstName,
            currentUser.LastName,
            currentUser.UserName,
            currentUser.Email
        );

        eventBus.Publish(
            request.InventoryStockId,
            new QrScanBusEvent(
                SseEventTypes.ParticipantJoined,
                JsonSerializer.Serialize(
                    new ParticipantSummaryDto
                    {
                        UserId = userId,
                        // The joiner is the caller who just authenticated — never a deleted account.
                        User = new UserDisplay(displayName, IsDeleted: false),
                        ScansCount = 0,
                        LastScanAt = null,
                    },
                    JsonSerializerOptions.Web
                )
            )
        );

        return Result.Success();
    }
}
