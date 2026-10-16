using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.OrderTracking.Setup.SyncNow;

/// <summary>
/// Reads the web shop now instead of at the next turn — the orders, and the products too when asked (a product just
/// added in ikas). Queued on the sync's own lock, so it never runs beside a scheduled turn.
/// </summary>
public sealed record SyncOrderTrackingNowCommand(bool RefreshCatalog) : ICommand, ITenantScoped;

internal sealed class SyncOrderTrackingNowCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderTrackingSyncScheduler sync
) : ICommandHandler<SyncOrderTrackingNowCommand>
{
    public async Task<Result> Handle(SyncOrderTrackingNowCommand request, CancellationToken cancellationToken)
    {
        if (
            !await context.MarketplaceConnections.AnyAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken)
        )
            return Result.Failure(MarketplaceErrors.NotConnected);

        sync.RunNow(currentUser.TenantId!.Value, request.RefreshCatalog);
        return Result.Success();
    }
}
