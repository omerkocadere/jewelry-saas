using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Services;

/// <inheritdoc />
/// <remarks>
/// <para><b>Asked about the tenant the caller names.</b> A tenant's own request reads it through the tenant filter. The
/// platform, which manages every tenant and stands in none, reads across tenants narrowed to the one it names — every
/// read, so a seat guard never counts the subscription in and the people out. Asked by a tenant about another tenant,
/// it reads nothing.</para>
/// </remarks>
public sealed class SubscriptionLimitService(IApplicationDbContext dbContext) : ISubscriptionLimitService
{
    public async Task<LimitCheckResult> CanAddUserAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var seatCount = subscription?.SeatCount ?? 1;

        var currentCount = await dbContext.Users.WithinScope().CountAsync(u => u.TenantId == tenantId);
        return new LimitCheckResult(currentCount < seatCount, currentCount, seatCount);
    }

    public async Task<LimitCheckResult> CanAddProductAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var productLimit = subscription?.GetEffectiveProductLimit();

        var currentCount = await dbContext.Products.WithinScope().CountAsync(p => p.TenantId == tenantId);
        var allowed = productLimit is null || currentCount < productLimit.Value;
        return new LimitCheckResult(allowed, currentCount, productLimit);
    }

    public async Task<UsageInfo> GetCurrentUsageAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var limits = new SubscriptionLimits(subscription?.SeatCount ?? 1, subscription?.GetEffectiveProductLimit());

        var userCount = await dbContext.Users.WithinScope().CountAsync(u => u.TenantId == tenantId);
        var productCount = await dbContext.Products.WithinScope().CountAsync(p => p.TenantId == tenantId);
        var storeCount = await dbContext.Stores.WithinScope().CountAsync(s => s.TenantId == tenantId);

        return new UsageInfo(userCount, productCount, storeCount, limits);
    }

    private Task<Subscription?> GetSubscriptionWithPlanAsync(int tenantId) =>
        dbContext.Subscriptions.WithinScope().AsNoTracking().ForTenant(tenantId).SingleOrDefaultAsync();
}
