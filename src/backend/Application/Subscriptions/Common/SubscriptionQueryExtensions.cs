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
    /// <para>The unique constraint on Subscriptions(TenantId) guarantees exactly one subscription per tenant.
    /// Use <see cref="Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync{TSource}(IQueryable{TSource}, System.Threading.CancellationToken)"/>
    /// to enforce the single-result expectation.</para>
    ///
    /// <para><b>It names the tenant; it does not lift the tenant filter.</b> In the tenant's own scope it composes on
    /// the set as it is. The platform, which names a tenant it does not stand in, composes it after
    /// <c>AcrossTenants()</c>, which lifts the filter for the included payments too.</para>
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
/// Defines how periods should be included when querying subscriptions.
/// </summary>
public enum PeriodIncludeStrategy
{
    /// <summary>No periods are included. Use when only subscription-level fields are needed.</summary>
    None,

    /// <summary>All periods ordered by PeriodStart ascending, each with its payments.</summary>
    All,
}
