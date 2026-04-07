using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Events;

/// <summary>
/// Handler that invalidates subscription cache when status changes
/// </summary>
public sealed partial class InvalidateSubscriptionCache(
    ISubscriptionStatusService statusService,
    ILogger<InvalidateSubscriptionCache> logger
) : INotificationHandler<SubscriptionStatusChangedEvent>
{
    public async Task Handle(SubscriptionStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        try
        {
            LogInvalidatingSubscriptionCache(notification.TenantId);
            await statusService.InvalidateCacheAsync(notification.TenantId, cancellationToken);
        }
        catch (Exception ex)
        {
            LogCacheInvalidationFailed(ex, notification.TenantId);
        }
    }

    [LoggerMessage(LogLevel.Debug, "Invalidating subscription cache for tenant {TenantId}")]
    private partial void LogInvalidatingSubscriptionCache(int tenantId);

    [LoggerMessage(LogLevel.Warning, "Failed to invalidate subscription cache for tenant {TenantId}")]
    private partial void LogCacheInvalidationFailed(Exception exception, int tenantId);
}
