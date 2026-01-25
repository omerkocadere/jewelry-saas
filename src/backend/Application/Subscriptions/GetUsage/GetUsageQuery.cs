using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Subscriptions.GetUsage;

/// <summary>
/// Get current usage and limits for a tenant
/// </summary>
public sealed record GetUsageQuery(int TenantId) : IQuery<UsageInfoDto>;

public sealed class GetUsageQueryHandler(
    IApplicationDbContext dbContext,
    ISubscriptionLimitService limitService,
    ICurrentUser currentUser
) : IQueryHandler<GetUsageQuery, UsageInfoDto>
{
    public async Task<Result<UsageInfoDto>> Handle(GetUsageQuery request, CancellationToken cancellationToken)
    {
        int tenantId;

        if (currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId;

            // Validate tenant exists
            var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken);
            if (!tenantExists)
                return Result.Failure<UsageInfoDto>(TenantErrors.NotFound);
        }
        else if (currentUser.IsTenantAdmin)
        {
            tenantId = currentUser.TenantId!.Value;
        }
        else
        {
            // Unauthorized: User is neither SuperAdmin nor TenantAdmin
            return Result.Failure<UsageInfoDto>(SubscriptionErrors.GetByTenantUnauthorized);
        }

        // Get ACTIVE subscription to determine current plan
        // CRITICAL: Every tenant MUST have an active subscription to query usage
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .WhereActiveTenant(tenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<UsageInfoDto>(SubscriptionErrors.NotFound);
        }

        var usage = await limitService.GetCurrentUsageAsync(tenantId);

        var dto = new UsageInfoDto
        {
            UserCount = usage.UserCount,
            ProductCount = usage.ProductCount,
            StoreCount = usage.StoreCount,
            Plan = subscription.Plan,
            Limits = new PlanLimitsDto
            {
                MaxUsers = usage.Limits.MaxUsers,
                MaxProducts = usage.Limits.MaxProducts,
                MaxStores = usage.Limits.MaxStores,
                Features = usage.Limits.Features,
            },
        };

        return Result.Success(dto);
    }
}
