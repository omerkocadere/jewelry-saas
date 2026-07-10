using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Subscriptions.GetByTenant;

public sealed record GetSubscriptionByTenantQuery(int TenantId) : IQuery<SubscriptionDetailDto?>;

public sealed class GetSubscriptionByTenantQueryHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> subscriptionOptions,
    ICurrentUser currentUser,
    ISubscriptionLimitService subscriptionLimitService,
    TimeProvider timeProvider
) : IQueryHandler<GetSubscriptionByTenantQuery, SubscriptionDetailDto?>
{
    private readonly int _suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;

    public async Task<Result<SubscriptionDetailDto?>> Handle(
        GetSubscriptionByTenantQuery request,
        CancellationToken cancellationToken
    )
    {
        int tenantId;

        if (currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId;
        }
        else if (currentUser.IsTenantAdmin)
        {
            tenantId = currentUser.TenantId!.Value;
        }
        else
        {
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.AccessDenied);
        }

        // Fetch the tenant's VIP flag and validate existence (for SuperAdmin requests).
        // TenantAdmin: tenant is always valid from auth claims, but we still need IsVip.
        var tenant = await dbContext
            .Tenants.Where(t => t.Id == tenantId)
            .Select(t => new { t.IsVip })
            .SingleOrDefaultAsync(cancellationToken);

        if (tenant is null)
            return Result.Failure<SubscriptionDetailDto?>(TenantErrors.NotFound);

        var tenantIsVip = tenant.IsVip;

        // CRITICAL: Database constraint guarantees only one active subscription per tenant.
        // Full entity needed (not projection) because status is computed via domain methods.
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.NotFound);
        }

        // Plan is always loaded: ForTenant() always calls .Include(s => s.Plan).
        var effectivePricePerSeat = subscription.GetEffectivePricePerSeat();

        var planInfo = new PlanInfoDto
        {
            PlanId = subscription.Plan!.Id,
            PlanName = subscription.Plan.Name,
            EnabledModules = subscription.GetEffectiveModules(),
            PricePerSeat = effectivePricePerSeat,
        };

        var paymentsDto = await dbContext
            .Payments.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.PaidAt)
            .ProjectToListAsync<PaymentDto>(cancellationToken);

        var now = timeProvider.GetUtcToday();

        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, now);

        // CurrentPeriod can be null for Inactive subscriptions (all periods expired)
        var currentPeriodDto = snapshot.CurrentPeriod?.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Days until expiry based on latest paid/trial period (null for Inactive/Suspended)
        var latestValidPeriod = snapshot.Status is SubscriptionStatus.Active or SubscriptionStatus.Overdue
            ? subscription.GetLatestValidPeriod()
            : null;

        // Floor at 0: during Overdue the latest paid period's PeriodEnd is already in the past,
        // which would otherwise render as a negative "days until expiry" in the UI. This is the
        // paid-through countdown (paired with PaidUntilDate); the X-Days-Remaining header measures
        // the different next-status-transition distance and is computed from the snapshot.
        var daysUntilExpiry = latestValidPeriod is not null
            ? (int?)Math.Max(0, latestValidPeriod.PeriodEnd.DayNumber - now.DayNumber)
            : null;
        var paidUntilDate = latestValidPeriod?.PeriodEnd;

        var usage = await subscriptionLimitService.GetCurrentUsageAsync(tenantId);
        var usageDto = new UsageInfoDto
        {
            UserCount = usage.UserCount,
            ProductCount = usage.ProductCount,
            StoreCount = usage.StoreCount,
            Plan = planInfo,
            Limits = new SubscriptionLimitsDto
            {
                SeatCount = usage.Limits.SeatCount,
                ProductLimit = usage.Limits.ProductLimit,
            },
        };

        var standardPrice = effectivePricePerSeat * subscription.SeatCount;
        var monthlyNet = subscription.GetMonthlyNetAmount();

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Id = subscription.Id,
                Plan = planInfo,
                BillingCycle = subscription.BillingCycle,
                SeatCount = subscription.SeatCount,
                EffectivePricePerSeat = effectivePricePerSeat,
                EffectiveProductLimit = subscription.GetEffectiveProductLimit(),
                MonthlyDiscount = subscription.MonthlyDiscount,
                ProductLimitOverride = subscription.ProductLimitOverride,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = snapshot.Status,
                AccessLevel = snapshot.AccessLevel,
                DaysUntilExpiry = daysUntilExpiry,
                PaidUntilDate = paidUntilDate,
                CurrentPeriod = currentPeriodDto,
                Usage = usageDto,
                StandardPrice = standardPrice,
                MonthlyNet = monthlyNet,
                CancelAtPeriodEnd = subscription.CancelAtPeriodEnd,
                // CancellationReason is an internal operator note — not disclosed to TenantAdmin.
                CancellationReason = currentUser.IsSuperAdmin ? subscription.CancellationReason : null,
                IsVip = tenantIsVip,
            }
        );
    }
}
