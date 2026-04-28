using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Subscriptions.GetUsage;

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
            return Result.Failure<UsageInfoDto>(SubscriptionErrors.AccessDenied);
        }

        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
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
            Plan = new PlanInfoDto
            {
                PlanId = subscription.Plan.Id,
                PlanName = subscription.Plan.Name,
                EnabledModules = subscription.GetEffectiveModules(),
                PricePerSeat = subscription.GetEffectivePricePerSeat(),
            },
            Limits = new SubscriptionLimitsDto
            {
                SeatCount = usage.Limits.SeatCount,
                ProductLimit = usage.Limits.ProductLimit,
            },
        };

        return Result.Success(dto);
    }
}
