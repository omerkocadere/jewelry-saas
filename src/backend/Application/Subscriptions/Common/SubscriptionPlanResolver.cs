using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// The two ways a new tenant's plan is chosen, both enforcing the "assigned plans must be active"
/// business rule. Callers pass one as a resolver into <c>TenantProvisioningService.ProvisionAsync</c>,
/// which invokes it inside the provisioning transaction so the plan is EF-tracked in that scope.
/// </summary>
public static class SubscriptionPlanResolver
{
    /// <summary>Resolves an explicit plan by id (SuperAdmin's choice); must exist and be active.</summary>
    public static async Task<Result<SubscriptionPlan>> ResolveActivePlanAsync(
        this IApplicationDbContext dbContext,
        int planId,
        CancellationToken cancellationToken
    )
    {
        var plan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == planId, cancellationToken);
        if (plan is null)
            return Result.Failure<SubscriptionPlan>(SubscriptionPlanErrors.NotFound);
        if (!plan.IsActive)
            return Result.Failure<SubscriptionPlan>(SubscriptionPlanErrors.Inactive);

        return Result.Success(plan);
    }

    /// <summary>Resolves the default self-service plan — the oldest active one with the counter (a
    /// deterministic entry tier; unordered selection would pick an arbitrary plan when several are active).</summary>
    public static async Task<Result<SubscriptionPlan>> ResolveDefaultActivePlanAsync(
        this IApplicationDbContext dbContext,
        CancellationToken cancellationToken
    )
    {
        // A shop that registers itself is a jeweler buying the counter: a trial on an online-orders-only plan
        // would open with every counter screen locked. Plans carry no price to rank by, so the first one made is
        // the entry tier.
        var plan = await dbContext
            .SubscriptionPlans.Where(p => p.IsActive && (p.EnabledModules & TenantModules.Core) == TenantModules.Core)
            .OrderBy(p => p.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return plan is null
            ? Result.Failure<SubscriptionPlan>(SubscriptionPlanErrors.NotFound)
            : Result.Success(plan);
    }
}
