using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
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

        // Fetch ACTIVE subscription with periods (need full entity for GetCurrentStatus domain logic)
        // CRITICAL: Database constraint guarantees only one active subscription per tenant
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.NotFound);
        }

        // Mapster for subscription (only maps Id, Plan, BillingCycle)
        var subscriptionDto = subscription.Adapt<SubscriptionDto>();

        // Projection for payments - only fetch needed columns from database
        var paymentsDto = await dbContext
            .Payments.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.PaidAt)
            .ProjectToListAsync<PaymentDto>(cancellationToken);

        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // Compute status snapshot in single call - contains everything we need
        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, now);

        // CurrentPeriod can be null for Inactive subscriptions (all periods expired)
        // This is NOT a data integrity issue — it's the expected state for expired/new subscriptions
        var currentPeriodDto = snapshot.CurrentPeriod?.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        // TenantAdmin only needs current period (already in currentPeriodDto)
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Days until expiry & Paid until date (based on LATEST PAID OR TRIAL period's PeriodEnd)
        int? daysUntilExpiry = null;
        DateOnly? paidUntilDate = null;
        if (snapshot.Status is SubscriptionStatus.Active or SubscriptionStatus.Overdue)
        {
            // Use domain method for consistent logic across queries
            var latestValidPeriod = subscription.GetLatestValidPeriod();

            if (latestValidPeriod is not null)
            {
                daysUntilExpiry = latestValidPeriod.PeriodEnd.DayNumber - now.DayNumber;
                paidUntilDate = latestValidPeriod.PeriodEnd;
            }
        }

        // Get current usage information
        var usage = await subscriptionLimitService.GetCurrentUsageAsync(tenantId);

        // Get standard price for current plan
        var standardPrice = subscriptionOptions.Value.GetMonthlyPrice(subscription.Plan);

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Subscription = subscriptionDto,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = snapshot.Status,
                AccessLevel = snapshot.AccessLevel,
                DaysUntilExpiry = daysUntilExpiry,
                PaidUntilDate = paidUntilDate,
                CurrentPeriod = currentPeriodDto,
                Usage = usage,
                StandardPrice = standardPrice,
                CancelAtPeriodEnd = subscription.CancelAtPeriodEnd,
                // CancellationReason is an internal operator note — not disclosed to TenantAdmin.
                CancellationReason = currentUser.IsSuperAdmin ? subscription.CancellationReason : null,
            }
        );
    }
}
