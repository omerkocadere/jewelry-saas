using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Extension methods for IQueryable&lt;Subscription&gt; to eliminate query duplication.
/// Follows Clean Architecture by keeping EF Core query logic in Application layer.
/// </summary>
public static class SubscriptionQueryExtensions
{
    /// <summary>
    /// Filters for the active subscription of a tenant (EndedAt == null).
    /// Database constraint ensures only ONE active subscription per tenant.
    /// Optionally includes periods based on the specified strategy.
    /// </summary>
    /// <param name="query">The subscription queryable.</param>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="includePeriods">Strategy for including periods: None, LatestOnly, or All.</param>
    /// <returns>Filtered queryable for active tenant subscription.</returns>
    /// <remarks>
    /// CRITICAL: Partial unique index IX_Subscriptions_TenantId_Active guarantees
    /// only one active subscription per tenant (WHERE EndedAt IS NULL).
    /// Use SingleOrDefaultAsync() to enforce single-result expectation.
    /// </remarks>
    public static IQueryable<Subscription> WhereActiveTenant(
        this IQueryable<Subscription> query,
        int tenantId,
        PeriodIncludeStrategy includePeriods = PeriodIncludeStrategy.LatestOnly
    )
    {
        // CRITICAL: No OrderBy needed - database constraint guarantees single result
        // If multiple results exist, it's a data integrity violation
        var filteredQuery = query.Where(s => s.TenantId == tenantId && s.EndedAt == null);

        return includePeriods switch
        {
            PeriodIncludeStrategy.LatestOnly => filteredQuery
                .Include(s => s.Periods.OrderByDescending(p => p.PeriodStart).Take(1))
                    .ThenInclude(p => p.Payments),
            PeriodIncludeStrategy.All => filteredQuery
                .Include(s => s.Periods.OrderBy(p => p.PeriodStart))
                    .ThenInclude(p => p.Payments),
            _ => filteredQuery,
        };
    }
}

/// <summary>
/// Defines how periods should be included when querying subscriptions.
/// </summary>
public enum PeriodIncludeStrategy
{
    /// <summary>No periods are included.</summary>
    None,

    /// <summary>Only the latest period (ordered by PeriodStart descending, take 1).</summary>
    LatestOnly,

    /// <summary>All periods (ordered by PeriodStart ascending).</summary>
    All,
}
