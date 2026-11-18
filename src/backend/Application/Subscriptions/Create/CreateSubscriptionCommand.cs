using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Create;

public sealed record CreateSubscriptionCommand(
    int TenantId,
    int PlanId,
    BillingCycle BillingCycle,
    int SeatCount,
    int? ProductLimitOverride,
    bool IsTrial = false
) : ICommand<int>;

public sealed class CreateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    SubscriptionStatusChangeNotifier statusChangeNotifier,
    TimeProvider timeProvider
) : ICommandHandler<CreateSubscriptionCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    public async Task<Result<int>> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // The unique constraint on Subscriptions(TenantId) enforces one subscription per tenant.
        // The platform's request: the tenant it names, read across tenants.
        var subscriptionExists = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .AnyAsync(cancellationToken);

        if (subscriptionExists)
            return Result.Failure<int>(SubscriptionErrors.TenantAlreadyHasSubscription);

        var planResult = await dbContext.ResolveActivePlanAsync(request.PlanId, cancellationToken);
        if (planResult.IsFailure)
            return Result.Failure<int>(planResult.Error);
        var plan = planResult.Value;

        var today = timeProvider.GetUtcToday();

        var subscription = request.IsTrial
            ? Subscription.StartTrial(
                request.TenantId,
                plan,
                request.BillingCycle,
                today,
                _options.DefaultTrialDays,
                _options.GracePeriodDays,
                request.SeatCount
            )
            : Subscription.Create(request.TenantId, plan, request.BillingCycle, today, request.SeatCount);

        if (request.ProductLimitOverride is { } productLimit)
            subscription.SetProductLimitOverride(productLimit);

        dbContext.Subscriptions.Add(subscription);

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success(subscription.Id);
    }
}
