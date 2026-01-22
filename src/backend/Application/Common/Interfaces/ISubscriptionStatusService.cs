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
/// <param name="Plan">Current subscription plan (null if inactive)</param>
/// <param name="DaysUntilPeriodEnd">Days until subscription period ends (negative if already ended, null if no period)</param>
/// <param name="DaysUntilGraceEnd">Days until grace period ends (negative if already ended, null if no period)</param>
/// <param name="IsTrial">Indicates if current period is a trial (for trial-specific messages)</param>
public sealed record SubscriptionStatusInfo(
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    SubscriptionPlan Plan,
    int? DaysUntilPeriodEnd,
    int? DaysUntilGraceEnd,
    bool IsTrial
);
