using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Subscriptions.GetUsage;

public sealed record GetUsageQuery(int TenantId) : IQuery<UsageInfoDto>, ITenantScoped, IOpenToSuperAdmin;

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
            return Result.Failure<UsageInfoDto>(SubscriptionErrors.AccessDenied);
        }

        // Whose rows: the platform reads the shop it names across shops, narrowed to that one; a shop reads its own.
        var subscriptions = dbContext.DataScope.IsPlatform
            ? dbContext.Subscriptions.AcrossShops()
            : dbContext.Subscriptions;
        var subscription = await subscriptions
            .AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<UsageInfoDto>(SubscriptionErrors.NotFound);
        }

        var usage = await limitService.GetCurrentUsageAsync(tenantId);

        if (subscription.Plan is null)
            return Result.Failure<UsageInfoDto>(SubscriptionPlanErrors.NotFound);

        var dto = new UsageInfoDto
        {
            UserCount = usage.UserCount,
            ProductCount = usage.ProductCount,
            StoreCount = usage.StoreCount,
            Plan = PlanInfoDto.Of(subscription),
            Limits = new SubscriptionLimitsDto
            {
                SeatCount = usage.Limits.SeatCount,
                ProductLimit = usage.Limits.ProductLimit,
            },
        };

        return Result.Success(dto);
    }
}
