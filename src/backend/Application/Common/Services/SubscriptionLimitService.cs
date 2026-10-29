using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Services;

/// <inheritdoc />
/// <remarks>
/// <para><b>Asked about the shop the caller names.</b> A shop's own request reads it through the tenant filter. The
/// platform, which manages every shop and stands in none, reads across shops narrowed to the one it names — every
/// read, so a seat guard never counts the subscription in and the people out. Asked by a shop about another shop, it
/// reads nothing.</para>
/// </remarks>
public sealed class SubscriptionLimitService(IApplicationDbContext dbContext) : ISubscriptionLimitService
{
    public async Task<LimitCheckResult> CanAddUserAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var seatCount = subscription?.SeatCount ?? 1;

        var currentCount = await Accounts().CountAsync(u => u.TenantId == tenantId);
        return new LimitCheckResult(currentCount < seatCount, currentCount, seatCount);
    }

    public async Task<LimitCheckResult> CanAddProductAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var productLimit = subscription?.GetEffectiveProductLimit();

        var currentCount = await Rows(dbContext.Products).CountAsync(p => p.TenantId == tenantId);
        var allowed = productLimit is null || currentCount < productLimit.Value;
        return new LimitCheckResult(allowed, currentCount, productLimit);
    }

    public async Task<UsageInfo> GetCurrentUsageAsync(int tenantId)
    {
        var subscription = await GetSubscriptionWithPlanAsync(tenantId);
        var limits = new SubscriptionLimits(subscription?.SeatCount ?? 1, subscription?.GetEffectiveProductLimit());

        var userCount = await Accounts().CountAsync(u => u.TenantId == tenantId);
        var productCount = await Rows(dbContext.Products).CountAsync(p => p.TenantId == tenantId);
        var storeCount = await Rows(dbContext.Stores).CountAsync(s => s.TenantId == tenantId);

        return new UsageInfo(userCount, productCount, storeCount, limits);
    }

    private Task<Subscription?> GetSubscriptionWithPlanAsync(int tenantId) =>
        Rows(dbContext.Subscriptions).AsNoTracking().ForTenant(tenantId).SingleOrDefaultAsync();

    /// <summary>The set as the caller's scope reads it: across shops for the platform, the shop's own otherwise.</summary>
    private IQueryable<T> Rows<T>(DbSet<T> set)
        where T : class => dbContext.DataScope.IsPlatform ? set.AcrossShops() : set;

    /// <inheritdoc cref="Rows{T}"/>
    private IQueryable<IUser> Accounts() =>
        dbContext.DataScope.IsPlatform ? dbContext.Users.AcrossShops() : dbContext.Users;
}
