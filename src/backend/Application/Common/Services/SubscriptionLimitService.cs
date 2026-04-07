using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Common.Services;

/// <summary>
/// Service for checking subscription plan limits and feature availability.
/// </summary>
/// <remarks>
/// <para>
/// <b>Performance:</b> Uses ISubscriptionStatusService cache instead of direct DB queries.
/// Plan information is already cached (event-driven invalidation), eliminating redundant
/// DB queries on every limit check.
/// </para>
/// <para>
/// <b>Multi-Tenancy Note:</b> Manual TenantId filtering is required because:
/// - SuperAdmin (CurrentTenantId = null) bypasses global tenant filter
/// - This service is called with explicit tenantId parameter
/// - Global soft-delete filter (!IsDeleted) is automatically applied
/// </para>
/// </remarks>
public sealed partial class SubscriptionLimitService(
    IApplicationDbContext dbContext,
    ISubscriptionStatusService statusService,
    IOptions<SubscriptionOptions> options,
    ILogger<SubscriptionLimitService> logger
) : ISubscriptionLimitService
{
    private readonly SubscriptionOptions _options = options.Value;

    private async Task<PlanLimits> GetCurrentLimitsAsync(int tenantId)
    {
        // Use cached subscription status instead of direct DB query
        // Plan information is already cached and invalidated via SubscriptionStatusChangedEvent
        var statusInfo = await statusService.GetStatusAsync(tenantId);
        var plan = statusInfo.Plan;

        var limitsOptions = _options.GetLimitsForPlan(plan);

        return new PlanLimits(
            limitsOptions.MaxUsers,
            limitsOptions.MaxProducts,
            limitsOptions.MaxStores,
            limitsOptions.Features
        );
    }

    public async Task<LimitCheckResult> CanAddUserAsync(int tenantId)
    {
        var limits = await GetCurrentLimitsAsync(tenantId);

        // NOTE: Manual TenantId filter required - SuperAdmin bypasses global filter
        // NOTE: IUser doesn't implement ISoftDeletable, so no IsDeleted filter needed
        var currentCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);

        return CheckLimit(currentCount, limits.MaxUsers, "user", "kullanıcı");
    }

    public async Task<LimitCheckResult> CanAddProductAsync(int tenantId)
    {
        var limits = await GetCurrentLimitsAsync(tenantId);

        // NOTE: Manual TenantId filter required - SuperAdmin bypasses global filter
        // NOTE: !IsDeleted filter NOT needed - global soft-delete filter handles this
        var currentCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);

        return CheckLimit(currentCount, limits.MaxProducts, "product", "ürün");
    }

    public async Task<LimitCheckResult> CanAddStoreAsync(int tenantId)
    {
        var limits = await GetCurrentLimitsAsync(tenantId);

        // NOTE: Manual TenantId filter required - SuperAdmin bypasses global filter
        // NOTE: !IsDeleted filter NOT needed - global soft-delete filter handles this
        var currentCount = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

        return CheckLimit(currentCount, limits.MaxStores, "store", "mağaza");
    }

    public async Task<bool> HasFeatureAsync(int tenantId, string feature)
    {
        var limits = await GetCurrentLimitsAsync(tenantId);
        return limits.Features.Contains(feature, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<UsageInfo> GetCurrentUsageAsync(int tenantId)
    {
        var limits = await GetCurrentLimitsAsync(tenantId);

        // NOTE: Manual TenantId filters required - SuperAdmin bypasses global filter
        // NOTE: !IsDeleted filters NOT needed - global soft-delete filter handles this (except Users)
        var userCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
        var productCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
        var storeCount = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

        return new UsageInfo(userCount, productCount, storeCount, limits);
    }

    private LimitCheckResult CheckLimit(int currentCount, int maxLimit, string resourceType, string resourceTypeTr)
    {
        // -1 means unlimited
        if (maxLimit == -1)
        {
            return new LimitCheckResult(true, currentCount, maxLimit);
        }

        var isAllowed = currentCount < maxLimit;
        var message = isAllowed
            ? null
            : $"Maksimum {resourceTypeTr} limitine ulaşıldı ({maxLimit}). Planınızı yükseltin.";

        LogLimitCheck(resourceType, currentCount, maxLimit, isAllowed);

        return new LimitCheckResult(isAllowed, currentCount, maxLimit, message);
    }

    [LoggerMessage(
        LogLevel.Debug,
        "Limit check for {ResourceType}: Current={Current}, Limit={Limit}, Allowed={Allowed}"
    )]
    private partial void LogLimitCheck(string resourceType, int current, int limit, bool allowed);
}
