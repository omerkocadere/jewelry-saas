using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Service for managing subscription status with caching
/// </summary>
public interface ISubscriptionStatusService
{
    /// <summary>
    /// Get cached subscription status for a tenant
    /// </summary>
    Task<SubscriptionStatusInfo> GetStatusAsync(int tenantId);

    /// <summary>
    /// Invalidate cached status for a tenant (call after subscription changes)
    /// </summary>
    Task InvalidateCacheAsync(int tenantId);
}

/// <summary>
/// Cached subscription status information
/// </summary>
/// <param name="Status">Current subscription status</param>
/// <param name="AccessLevel">Current access level</param>
/// <param name="Plan">Current subscription plan</param>
/// <param name="DaysRemaining">Days remaining until status changes (meaning depends on Status: Active=period end, Overdue=grace end, Suspended=suspension end, Inactive=null). Always >= 0 when present.</param>
/// <param name="IsTrial">Indicates if current period is a trial (for trial-specific messages)</param>
public sealed record SubscriptionStatusInfo(
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    SubscriptionPlan Plan,
    int? DaysRemaining,
    bool IsTrial
);
