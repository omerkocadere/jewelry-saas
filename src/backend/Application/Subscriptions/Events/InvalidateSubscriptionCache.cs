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
            LogInvalidatingSubscriptionCache(logger, notification.TenantId);
            await statusService.InvalidateCacheAsync(notification.TenantId, cancellationToken);
        }
        catch (Exception ex)
        {
            LogCacheInvalidationFailed(logger, ex, notification.TenantId);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Invalidating subscription cache for tenant {TenantId}")]
    private static partial void LogInvalidatingSubscriptionCache(ILogger logger, int tenantId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to invalidate subscription cache for tenant {TenantId}")]
    private static partial void LogCacheInvalidationFailed(ILogger logger, Exception ex, int tenantId);
}
