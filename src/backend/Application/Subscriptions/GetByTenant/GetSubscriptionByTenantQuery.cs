using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Subscriptions.GetByTenant;

public sealed record GetSubscriptionByTenantQuery(int TenantId)
    : IQuery<SubscriptionDetailDto?>,
        ITenantScoped,
        IOpenToSuperAdmin;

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
        IQueryable<Subscription> subscriptions;
        IQueryable<Payment> payments;

        if (currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId;

            // The platform reads the shop it names: across shops, narrowed to that one.
            subscriptions = dbContext.Subscriptions.AcrossShops();
            payments = dbContext.Payments.AcrossShops();
        }
        else if (currentUser.IsTenantAdmin)
        {
            tenantId = currentUser.TenantId!.Value;
            subscriptions = dbContext.Subscriptions;
            payments = dbContext.Payments;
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
        var subscription = await subscriptions
            .AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.NotFound);
        }

        // Plan is always loaded: ForTenant() always calls .Include(s => s.Plan).
        var planInfo = PlanInfoDto.Of(subscription);

        var paymentsDto = await payments
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.PaidAt)
            .ProjectToListAsync<PaymentDto>(cancellationToken);

        var today = timeProvider.GetUtcToday();

        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, today);

        // CurrentPeriod can be null for Inactive subscriptions (all periods expired)
        var currentPeriodDto = snapshot.CurrentPeriod?.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Paid-through date = end of the latest paid/valid period (null for Inactive/Suspended). Kept as
        // an absolute date for the fair-billing preview; the day countdown comes from the snapshot below.
        var latestValidPeriod = snapshot.Status is SubscriptionStatus.Active or SubscriptionStatus.Overdue
            ? subscription.GetLatestValidPeriod()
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

        var nextPeriodStart = subscription.GetNextPeriodStart(today);

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Id = subscription.Id,
                Plan = planInfo,
                BillingCycle = subscription.BillingCycle,
                SeatCount = subscription.SeatCount,
                EffectiveProductLimit = subscription.GetEffectiveProductLimit(),
                ProductLimitOverride = subscription.ProductLimitOverride,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = snapshot.Status,
                AccessLevel = snapshot.AccessLevel,
                DaysRemaining = snapshot.DaysRemaining,
                PaidUntilDate = paidUntilDate,
                NextPeriodStartDate = nextPeriodStart.Date,
                IsNextPeriodFreshStart = nextPeriodStart.IsFreshStart,
                CurrentPeriod = currentPeriodDto,
                Usage = usageDto,
                CancelAtPeriodEnd = subscription.CancelAtPeriodEnd,
                // CancellationReason is an internal operator note — not disclosed to TenantAdmin.
                CancellationReason = currentUser.IsSuperAdmin ? subscription.CancellationReason : null,
                IsVip = tenantIsVip,
            }
        );
    }
}
