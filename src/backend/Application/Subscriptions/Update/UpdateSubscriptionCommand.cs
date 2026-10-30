using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Update;

/// <summary>
/// Patch a subscription: change plan, billing cycle, seat count and/or product-limit override in a single
/// atomic operation. Null fields are ignored (keep existing).
/// Existing period snapshots are not modified.
/// Downgrade follows the grandfather rule: existing data is preserved, new additions are blocked when over-limit.
/// </summary>
public sealed record UpdateSubscriptionCommand(
    int TenantId,
    int? NewPlanId,
    BillingCycle? NewBillingCycle,
    int? NewSeatCount,
    int? ProductLimitOverride
) : ICommand;

public sealed class UpdateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionLimitService limitService,
    SubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<UpdateSubscriptionCommand>
{
    public async Task<Result> Handle(UpdateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // The platform's request: the tenant it names, read across tenants.
        var subscription = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
            return Result.Failure(SubscriptionErrors.NotFound);

        var newPlan = subscription.Plan;
        if (request.NewPlanId is { } planId && planId != subscription.PlanId)
        {
            var planResult = await dbContext.ResolveActivePlanAsync(planId, cancellationToken);
            if (planResult.IsFailure)
                return Result.Failure(planResult.Error);
            newPlan = planResult.Value;
        }

        var newCycle = request.NewBillingCycle ?? subscription.BillingCycle;
        var newProductLimitOverride = request.ProductLimitOverride ?? subscription.ProductLimitOverride;
        var newSeatCount = request.NewSeatCount ?? subscription.SeatCount;

        var planCycleChanged = newPlan != subscription.Plan || newCycle != subscription.BillingCycle;
        var seatCountChanged = newSeatCount != subscription.SeatCount;
        var productLimitChanged = newProductLimitOverride != subscription.ProductLimitOverride;

        if (!planCycleChanged && !seatCountChanged && !productLimitChanged)
            return Result.Failure(SubscriptionErrors.UpdateNoChange);

        if (seatCountChanged)
        {
            var usage = await limitService.GetCurrentUsageAsync(request.TenantId);
            var seatChangeResult = subscription.ChangeSeatCount(newSeatCount, usage.UserCount);
            if (seatChangeResult.IsFailure)
                return seatChangeResult;
        }

        if (planCycleChanged)
            subscription.UpdatePlan(newPlan!, newCycle);
        if (productLimitChanged)
            subscription.SetProductLimitOverride(newProductLimitOverride);

        await dbContext.SaveChangesAsync(cancellationToken);
        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success();
    }
}
