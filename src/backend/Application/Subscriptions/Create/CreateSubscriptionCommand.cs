using KuyumSmart.Application.Subscriptions.Events;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Subscriptions.Create;

public sealed record CreateSubscriptionCommand(
    int TenantId,
    SubscriptionPlan Plan,
    BillingCycle BillingCycle,
    bool IsTrial = false
) : ICommand<int>;

public sealed class CreateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    IPublisher publisher,
    TimeProvider timeProvider
) : ICommandHandler<CreateSubscriptionCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    public async Task<Result<int>> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // Check if tenant already has an active subscription
        var existingSubscription = await dbContext
            .Subscriptions.Where(s => s.TenantId == request.TenantId && s.EndedAt == null)
            .AnyAsync(cancellationToken);

        if (existingSubscription)
        {
            return Result.Failure<int>(SubscriptionErrors.AlreadyHasActiveSubscription);
        }

        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);

        // Calculate period duration
        // Trial: days-based (e.g., 30 days)
        // Regular: months-based (e.g., 1 month for Monthly, 12 months for Yearly)
        var periodEnd = request.IsTrial
            ? now.AddDays(_options.DefaultTrialDays)
            : now.AddMonths((int)request.BillingCycle);

        var gracePeriodEnd = periodEnd.AddDays(_options.GracePeriodDays);

        var subscription = new Subscription
        {
            TenantId = request.TenantId,
            Plan = request.Plan,
            BillingCycle = request.BillingCycle,
            StartedAt = now,
            EndedAt = null,
            CancelAtPeriodEnd = false,
            CancellationReason = null,
        };

        // Create initial period
        var period = new SubscriptionPeriod
        {
            Subscription = subscription,
            PeriodStart = now,
            PeriodEnd = periodEnd,
            GracePeriodEnd = gracePeriodEnd,
            Amount = request.IsTrial ? 0 : CalculatePeriodPrice(request.Plan, request.BillingCycle),
            PlanSnapshot = request.Plan,
            IsTrial = request.IsTrial,
            PaymentId = null,
        };

        dbContext.Subscriptions.Add(subscription);
        dbContext.SubscriptionPeriods.Add(period);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Invalidate cache
        await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);

        return Result.Success(subscription.Id);
    }

    /// <summary>
    /// Calculates the total price for a subscription period based on plan and billing cycle.
    /// </summary>
    /// <param name="plan">The subscription plan (Basic, Pro, Enterprise)</param>
    /// <param name="cycle">The billing cycle (Monthly or Yearly)</param>
    /// <returns>The calculated price. Yearly subscriptions receive a discount.</returns>
    private decimal CalculatePeriodPrice(SubscriptionPlan plan, BillingCycle cycle)
    {
        var monthlyPrice = _options.GetMonthlyPrice(plan);

        if (cycle == BillingCycle.Monthly)
        {
            return monthlyPrice;
        }

        // Yearly: Apply discount
        var yearlyPrice = monthlyPrice * 12;
        var discount = yearlyPrice * (_options.Pricing.YearlyDiscountPercentage / 100);
        return yearlyPrice - discount;
    }
}
