using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Update;

/// <summary>
/// Patch a subscription: change plan, billing cycle, and/or per-tenant overrides.
/// Null override values are ignored (keep existing). To update an override, supply the new value.
/// Existing period snapshots are not modified.
/// Downgrade follows the grandfather rule: existing data is preserved, new additions are blocked when over-limit.
/// </summary>
public sealed record UpdateSubscriptionCommand(
    int TenantId,
    int? NewPlanId,
    BillingCycle? NewBillingCycle,
    decimal? PricePerSeatOverride,
    int? ProductLimitOverride
) : ICommand;

public sealed class UpdateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<UpdateSubscriptionCommand>
{
    public async Task<Result> Handle(UpdateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var subscription = await dbContext
            .Subscriptions.ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
            return Result.Failure(SubscriptionErrors.NotFound);

        var newPlan = subscription.Plan;
        if (request.NewPlanId is { } planId && planId != subscription.PlanId)
        {
            newPlan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == planId, cancellationToken);
            if (newPlan is null)
                return Result.Failure(SubscriptionPlanErrors.NotFound);
            if (!newPlan.IsActive)
                return Result.Failure(SubscriptionPlanErrors.Inactive);
        }

        var newCycle = request.NewBillingCycle ?? subscription.BillingCycle;
        var newPriceOverride = request.PricePerSeatOverride ?? subscription.PricePerSeatOverride;
        var newProductLimitOverride = request.ProductLimitOverride ?? subscription.ProductLimitOverride;

        var planCycleChanged = newPlan != subscription.Plan || newCycle != subscription.BillingCycle;
        var overridesChanged =
            newPriceOverride != subscription.PricePerSeatOverride
            || newProductLimitOverride != subscription.ProductLimitOverride;

        if (!planCycleChanged && !overridesChanged)
            return Result.Failure(SubscriptionErrors.UpdateNoChange);

        if (planCycleChanged)
            subscription.UpdatePlan(newPlan!, newCycle);
        if (overridesChanged)
            subscription.SetOverrides(newPriceOverride, newProductLimitOverride);

        await dbContext.SaveChangesAsync(cancellationToken);
        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success();
    }
}
