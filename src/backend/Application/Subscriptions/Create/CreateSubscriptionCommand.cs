using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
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
    ISubscriptionStatusChangeNotifier statusChangeNotifier,
    TimeProvider timeProvider
) : ICommandHandler<CreateSubscriptionCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    public async Task<Result<int>> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // The unique constraint on Subscriptions(TenantId) enforces one subscription per tenant.
        // A second subscription must never be created for the same tenant.
        var subscriptionExists = await dbContext
            .Subscriptions.ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .AnyAsync(cancellationToken);

        if (subscriptionExists)
        {
            return Result.Failure<int>(SubscriptionErrors.TenantAlreadyHasSubscription);
        }

        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        var subscription = new Subscription
        {
            TenantId = request.TenantId,
            Plan = request.Plan,
            BillingCycle = request.BillingCycle,
            StartedAt = now,
            CancelAtPeriodEnd = false, // Default: auto-renewal enabled
            CancellationReason = null,
        };

        dbContext.Subscriptions.Add(subscription);

        // CRITICAL: Only create period for TRIAL subscriptions
        // Non-trial subscriptions wait for first payment (RecordPayment will create period)
        if (request.IsTrial)
        {
            var trialPeriod = new SubscriptionPeriod
            {
                Subscription = subscription,
                PeriodStart = now,
                PeriodEnd = now.AddDays(_options.DefaultTrialDays),
                GracePeriodEnd = now.AddDays(_options.DefaultTrialDays + _options.GracePeriodDays),
                Amount = 0,
                PlanSnapshot = request.Plan,
                IsTrial = true,
            };

            dbContext.SubscriptionPeriods.Add(trialPeriod);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success(subscription.Id);
    }
}
