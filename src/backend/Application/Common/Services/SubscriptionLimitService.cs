namespace KuyumSmart.Application.Common.Services;

// Manual TenantId filters are required: SuperAdmin has TenantId=null so the global EF filter is bypassed.
public sealed class SubscriptionLimitService(IApplicationDbContext dbContext) : ISubscriptionLimitService
{
    public async Task<LimitCheckResult> CanAddUserAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var seatCount = subscription?.SeatCount ?? 1;

        var currentCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
        return new LimitCheckResult(currentCount < seatCount, currentCount, seatCount);
    }

    public async Task<LimitCheckResult> CanAddProductAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var productLimit = subscription?.GetEffectiveProductLimit();

        var currentCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
        var allowed = productLimit is null || currentCount < productLimit.Value;
        return new LimitCheckResult(allowed, currentCount, productLimit);
    }

    public async Task<UsageInfo> GetCurrentUsageAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var limits = new SubscriptionLimits(subscription?.SeatCount ?? 1, subscription?.GetEffectiveProductLimit());

        var userCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
        var productCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
        var storeCount = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

        return new UsageInfo(userCount, productCount, storeCount, limits);
    }

    private Task<Domain.Subscriptions.Subscription?> GetSubscriptionWithPlanAsync(int tenantId) =>
        dbContext.Subscriptions.AsNoTracking().Include(s => s.Plan).FirstOrDefaultAsync(s => s.TenantId == tenantId);
}
