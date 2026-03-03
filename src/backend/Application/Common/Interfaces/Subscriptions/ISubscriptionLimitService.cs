namespace KuyumSmart.Application.Common.Interfaces.Subscriptions;

/// <summary>
/// Service for checking subscription plan limits and feature availability
/// </summary>
public interface ISubscriptionLimitService
{
    /// <summary>
    /// Get current plan limits for a tenant
    /// </summary>
    Task<PlanLimits> GetCurrentLimitsAsync(int tenantId);

    /// <summary>
    /// Check if tenant can add a new user
    /// </summary>
    Task<LimitCheckResult> CanAddUserAsync(int tenantId);

    /// <summary>
    /// Check if tenant can add a new product
    /// </summary>
    Task<LimitCheckResult> CanAddProductAsync(int tenantId);

    /// <summary>
    /// Check if tenant can add a new store
    /// </summary>
    Task<LimitCheckResult> CanAddStoreAsync(int tenantId);

    /// <summary>
    /// Check if tenant has access to a specific feature
    /// </summary>
    Task<bool> HasFeatureAsync(int tenantId, string feature);

    /// <summary>
    /// Get current usage information
    /// </summary>
    Task<UsageInfo> GetCurrentUsageAsync(int tenantId);
}

/// <summary>
/// Plan limits configuration
/// </summary>
/// <param name="MaxUsers">Maximum users allowed (-1 = unlimited)</param>
/// <param name="MaxProducts">Maximum products allowed (-1 = unlimited)</param>
/// <param name="MaxStores">Maximum stores allowed (-1 = unlimited)</param>
/// <param name="Features">Available features for this plan</param>
public sealed record PlanLimits(int MaxUsers, int MaxProducts, int MaxStores, string[] Features);

/// <summary>
/// Result of a limit check operation
/// </summary>
/// <param name="IsAllowed">Whether the operation is allowed</param>
/// <param name="CurrentCount">Current count of the resource</param>
/// <param name="Limit">Maximum allowed count (-1 = unlimited)</param>
/// <param name="Message">Optional message explaining the result</param>
public sealed record LimitCheckResult(bool IsAllowed, int CurrentCount, int Limit, string? Message = null);

/// <summary>
/// Current usage information for a tenant
/// </summary>
/// <param name="UserCount">Current number of users</param>
/// <param name="ProductCount">Current number of products</param>
/// <param name="StoreCount">Current number of stores</param>
/// <param name="Limits">Plan limits</param>
public sealed record UsageInfo(int UserCount, int ProductCount, int StoreCount, PlanLimits Limits);
