using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Extension methods for IQueryable&lt;Subscription&gt; to eliminate query duplication.
/// Follows Clean Architecture by keeping EF Core query logic in Application layer.
/// </summary>
public static class SubscriptionQueryExtensions
{
    /// <summary>
    /// Filters for the subscription of a tenant.
    /// Database unique index ensures ONE subscription per tenant at all times.
    /// Optionally includes periods based on the specified strategy.
    /// </summary>
    /// <param name="query">The subscription queryable.</param>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="includePeriods">Strategy for including periods. Defaults to <see cref="PeriodIncludeStrategy.None" /> — callers must opt in to load periods.</param>
    /// <returns>Filtered queryable for tenant subscription.</returns>
    /// <remarks>
    /// The unique constraint on Subscriptions(TenantId) guarantees exactly one subscription per tenant.
    /// Use <see cref="Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync{TSource}(IQueryable{TSource}, System.Threading.CancellationToken)"/>
    /// to enforce the single-result expectation.
    /// </remarks>
    public static IQueryable<Subscription> ForTenant(
        this IQueryable<Subscription> query,
        int tenantId,
        PeriodIncludeStrategy includePeriods = PeriodIncludeStrategy.None
    )
    {
        var filteredQuery = query.Where(s => s.TenantId == tenantId).Include(s => s.Plan);

        return includePeriods switch
        {
            PeriodIncludeStrategy.None => filteredQuery,
            PeriodIncludeStrategy.All => filteredQuery
                .AsSplitQuery()
                .Include(s => s.Periods.OrderBy(p => p.PeriodStart))
                    .ThenInclude(p => p.Payments),
            _ => throw new ArgumentOutOfRangeException(
                nameof(includePeriods),
                includePeriods,
                "Unknown PeriodIncludeStrategy value."
            ),
        };
    }
}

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

    /// <summary>Resolves the default self-service plan — the cheapest active one (a deterministic entry
    /// tier; unordered selection would pick an arbitrary plan when several are active).</summary>
    public static async Task<Result<SubscriptionPlan>> ResolveDefaultActivePlanAsync(
        this IApplicationDbContext dbContext,
        CancellationToken cancellationToken
    )
    {
        var plan = await dbContext
            .SubscriptionPlans.Where(p => p.IsActive)
            .OrderBy(p => p.PricePerSeat)
            .ThenBy(p => p.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return plan is null
            ? Result.Failure<SubscriptionPlan>(SubscriptionPlanErrors.NotFound)
            : Result.Success(plan);
    }
}

/// <summary>
/// Defines how periods should be included when querying subscriptions.
/// </summary>
public enum PeriodIncludeStrategy
{
    /// <summary>No periods are included. Use when only subscription-level fields are needed.</summary>
    None,

    /// <summary>All periods ordered by PeriodStart ascending, each with its payments.</summary>
    All,
}
