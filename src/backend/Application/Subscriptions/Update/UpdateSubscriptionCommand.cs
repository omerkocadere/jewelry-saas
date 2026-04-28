using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Update;

/// <summary>
/// Patch a subscription: change plan, billing cycle, seat count, monthly discount,
/// and/or product-limit override in a single atomic operation.
/// Null fields are ignored (keep existing). To clear a discount, pass <c>0</c>.
/// Existing period snapshots are not modified.
/// Downgrade follows the grandfather rule: existing data is preserved, new additions are blocked when over-limit.
/// </summary>
public sealed record UpdateSubscriptionCommand(
    int TenantId,
    int? NewPlanId,
    BillingCycle? NewBillingCycle,
    int? NewSeatCount,
    decimal? MonthlyDiscount,
    int? ProductLimitOverride
) : ICommand;

public sealed class UpdateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionLimitService limitService,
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
        var newDiscount = request.MonthlyDiscount ?? subscription.MonthlyDiscount;
        var newProductLimitOverride = request.ProductLimitOverride ?? subscription.ProductLimitOverride;
        var newSeatCount = request.NewSeatCount ?? subscription.SeatCount;

        // Sanity cap: a flat discount must never exceed gross monthly amount of the resolved plan/seat combo.
        // Prevents typo blast radius (e.g. 5400 instead of 54) silently producing free service.
        var grossMonthly = newSeatCount * newPlan!.PricePerSeat;
        if (newDiscount > grossMonthly)
            return Result.Failure(SubscriptionErrors.DiscountExceedsGross(newDiscount, grossMonthly));

        var planCycleChanged = newPlan != subscription.Plan || newCycle != subscription.BillingCycle;
        var seatCountChanged = newSeatCount != subscription.SeatCount;
        var overridesChanged =
            newDiscount != subscription.MonthlyDiscount || newProductLimitOverride != subscription.ProductLimitOverride;

        if (!planCycleChanged && !seatCountChanged && !overridesChanged)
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
        if (overridesChanged)
            subscription.SetMonthlyDiscountAndProductLimit(newDiscount, newProductLimitOverride);

        await dbContext.SaveChangesAsync(cancellationToken);
        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success();
    }
}
