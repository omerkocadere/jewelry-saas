using KuyumSmart.Application.Subscriptions.Common;

namespace KuyumSmart.Application.Common.Interfaces.Subscriptions;

/// <summary>
/// Service for managing subscription status with caching
/// </summary>
public interface ISubscriptionStatusService
{
    /// <summary>
    /// Get cached subscription status for a tenant
    /// </summary>
    Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default);

    /// <summary>
    /// Invalidate cached status for a tenant (call after subscription changes)
    /// </summary>
    Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default);
}
