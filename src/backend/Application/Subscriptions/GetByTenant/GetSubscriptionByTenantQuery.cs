using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using Mapster;
using Microsoft.Extensions.Options;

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

            // Validate tenant exists
            var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken);
            if (!tenantExists)
                return Result.Failure<SubscriptionDetailDto?>(TenantErrors.NotFound);
        }
        else if (currentUser.IsTenantAdmin)
        {
            tenantId = currentUser.TenantId!.Value;
        }
        else
        {
            // Explicit authorization failure for unauthorized users
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.GetByTenantUnauthorized);
        }

        // Fetch subscription with periods (need full entity for GetCurrentStatus domain logic)
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .IgnoreQueryFilters(["TenantFilter"])
            .Include(s => s.Periods)
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.NotFound);
        }

        // Mapster for subscription (only maps Id, Plan, BillingCycle)
        var subscriptionDto = subscription.Adapt<SubscriptionDto>();

        // Projection for payments - only fetch needed columns from database
        var paymentsDto = await dbContext
            .Payments.IgnoreQueryFilters(["TenantFilter"])
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.PaidAt)
            .ProjectToListAsync<PaymentDto>(cancellationToken);

        // Compute status and access level in single call (eliminates temporal coupling)
        var (currentStatus, accessLevel) = subscription.GetCurrentStatus(_suspensionPeriodDays);

        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // Current Period: Find the period containing TODAY (based on PeriodStart/PeriodEnd)
        // If null, there's a data integrity issue - no defensive fallback

        var currentPeriod = subscription
            .Periods.Where(p => now >= p.PeriodStart && now <= p.PeriodEnd)
            .OrderByDescending(p => p.PeriodStart)
            .FirstOrDefault();

        if (currentPeriod == null)
        {
            // Data integrity issue: No current period found for today
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.CurrentPeriodNotFound);
        }

        // Mapster for current period
        var currentPeriodDto = currentPeriod?.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        // TenantAdmin only needs current period (already in currentPeriodDto)
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Days until expiry & Paid until date (based on LATEST PAID period's PeriodEnd)
        int? daysUntilExpiry = null;
        DateOnly? paidUntilDate = null;
        if (currentStatus is SubscriptionStatus.Active or SubscriptionStatus.Overdue)
        {
            var latestPaidPeriod = subscription
                .Periods.Where(p => p.PaymentId != null)
                .OrderByDescending(p => p.PeriodEnd)
                .FirstOrDefault();

            if (latestPaidPeriod is not null)
            {
                daysUntilExpiry = latestPaidPeriod.GetDaysUntilExpiry(now);
                paidUntilDate = latestPaidPeriod.PeriodEnd;
            }
        }

        // Get current usage information
        var usage = await subscriptionLimitService.GetCurrentUsageAsync(tenantId, cancellationToken);

        // Get standard price for current plan
        var standardPrice = subscriptionOptions.Value.GetMonthlyPrice(subscription.Plan);

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Subscription = subscriptionDto,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = currentStatus,
                AccessLevel = accessLevel,
                DaysUntilExpiry = daysUntilExpiry,
                PaidUntilDate = paidUntilDate,
                CurrentPeriod = currentPeriodDto,
                Usage = usage,
                StandardPrice = standardPrice,
            }
        );
    }
}
