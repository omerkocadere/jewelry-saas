using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Services;

public sealed class SubscriptionStatusChangeNotifier(
    IPublisher publisher,
    ILogger<SubscriptionStatusChangeNotifier> logger
) : ISubscriptionStatusChangeNotifier
{
    public async Task NotifyChangedAsync(int tenantId)
    {
        // Post-commit notification is intentionally best-effort. The current handler
        // only invalidates derived cache state, and cache freshness also self-heals via TTL.
        try
        {
            await publisher.Publish(new SubscriptionStatusChangedEvent(tenantId), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to publish SubscriptionStatusChangedEvent for Tenant {TenantId} after subscription state changed",
                tenantId
            );
        }
    }
}
