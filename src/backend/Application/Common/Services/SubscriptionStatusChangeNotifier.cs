using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Services;

/// <summary>
/// Publishes the post-commit best-effort notification that subscription-derived read state changed.
/// </summary>
public sealed partial class SubscriptionStatusChangeNotifier(
    IPublisher publisher,
    ILogger<SubscriptionStatusChangeNotifier> logger
)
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
            LogPublishFailed(logger, ex, tenantId);
        }
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Failed to publish SubscriptionStatusChangedEvent for Tenant {TenantId} after subscription state changed"
    )]
    private static partial void LogPublishFailed(ILogger logger, Exception ex, int tenantId);
}
