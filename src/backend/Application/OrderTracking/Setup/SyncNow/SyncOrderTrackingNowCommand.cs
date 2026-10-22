using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.OrderTracking.Setup.SyncNow;

/// <summary>
/// Reads the web shop now instead of at the next turn — the orders, and the products too when asked (a product just
/// added in ikas). Queued on the sync's own lock, so it never runs beside a scheduled turn; the products are asked of
/// the settings, so a turn running when the button is pressed leaves them to the next, not undone.
/// </summary>
public sealed record SyncOrderTrackingNowCommand(bool RefreshCatalog) : ICommand, ITenantScoped;

internal sealed class SyncOrderTrackingNowCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderTrackingSyncScheduler sync,
    TimeProvider timeProvider
) : ICommandHandler<SyncOrderTrackingNowCommand>
{
    public async Task<Result> Handle(SyncOrderTrackingNowCommand request, CancellationToken cancellationToken)
    {
        if (
            !await context.MarketplaceConnections.AnyAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken)
        )
            return Result.Failure(MarketplaceErrors.NotConnected);

        var tenantId = currentUser.TenantId!.Value;
        if (request.RefreshCatalog)
        {
            var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
                context,
                tenantId,
                timeProvider.GetUtcNow(),
                cancellationToken
            );
            settings.AskForCatalog();
            await context.SaveChangesAsync(cancellationToken);
        }

        sync.RunNow(tenantId);
        return Result.Success();
    }
}
