namespace KuyumSmart.Application.Common.Interfaces.Subscriptions;

/// <summary>
/// Service for checking subscription seat and product limits.
/// </summary>
public interface ISubscriptionLimitService
{
    /// <summary>Check if the tenant can add a new user (against the paid SeatCount).</summary>
    Task<LimitCheckResult> CanAddUserAsync(int tenantId);

    /// <summary>Check if the tenant can add a new product (against the effective product limit; null = unlimited).</summary>
    Task<LimitCheckResult> CanAddProductAsync(int tenantId);

    /// <summary>Get the tenant''s current usage and effective limits.</summary>
    Task<UsageInfo> GetCurrentUsageAsync(int tenantId);
}

/// <summary>
/// Result of a limit check.
/// </summary>
/// <param name="IsAllowed">Whether the operation is allowed.</param>
/// <param name="CurrentCount">Current count of the resource.</param>
/// <param name="Limit">Maximum allowed count. <c>null</c> = unlimited.</param>
public sealed record LimitCheckResult(bool IsAllowed, int CurrentCount, int? Limit);

/// <summary>
/// Effective limits resolved from the subscription (plan default + tenant overrides).
/// </summary>
/// <param name="SeatCount">Paid user seats.</param>
/// <param name="ProductLimit">Effective product cap. <c>null</c> = unlimited.</param>
public sealed record SubscriptionLimits(int SeatCount, int? ProductLimit);

/// <summary>
/// Current usage and effective limits for a tenant.
/// </summary>
public sealed record UsageInfo(int UserCount, int ProductCount, int StoreCount, SubscriptionLimits Limits);
