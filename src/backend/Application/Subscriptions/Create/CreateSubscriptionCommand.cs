using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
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
        // CRITICAL: "Zombi Abonelik Yok" - Check if tenant already has an ACTIVE subscription
        // Active = EndedAt is null (not cancelled)
        // Database constraint IX_Subscriptions_TenantId_Active enforces single active subscription
        var existingSubscription = await dbContext
            .Subscriptions.WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.None)
            .AnyAsync(cancellationToken);

        if (existingSubscription)
        {
            return Result.Failure<int>(SubscriptionErrors.AlreadyHasActiveSubscription);
        }

        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);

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
                PaymentId = null,
            };

            dbContext.SubscriptionPeriods.Add(trialPeriod);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // Invalidate cache
        await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);

        return Result.Success(subscription.Id);
    }
}
