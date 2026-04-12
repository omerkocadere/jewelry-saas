using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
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

        var today = timeProvider.GetUtcToday();

        var subscription = request.IsTrial
            ? Subscription.StartTrial(
                request.TenantId,
                request.Plan,
                request.BillingCycle,
                today,
                _options.DefaultTrialDays,
                _options.GracePeriodDays
            )
            : Subscription.Create(request.TenantId, request.Plan, request.BillingCycle, today);

        dbContext.Subscriptions.Add(subscription);

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success(subscription.Id);
    }
}
