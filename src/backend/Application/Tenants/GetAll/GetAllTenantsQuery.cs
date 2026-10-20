using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.GetAll;

public record GetAllTenantsQuery : QueryParamsBase, IQuery<PaginatedList<TenantDto>>
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("name", "created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public int? SubscriptionPlanId { get; init; }
    public SubscriptionStatus? SubscriptionStatus { get; init; }
}

public class GetAllTenantsQueryHandler(
    IApplicationDbContext dbContext,
    IUserStatisticsService userStatistics,
    TimeProvider timeProvider,
    IOptions<SubscriptionOptions> subscriptionOptions
) : IQueryHandler<GetAllTenantsQuery, PaginatedList<TenantDto>>
{
    private readonly SubscriptionOptions _subscriptionOptions = subscriptionOptions.Value;

    public async Task<Result<PaginatedList<TenantDto>>> Handle(
        GetAllTenantsQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = timeProvider.GetUtcToday();

        // suspensionCutoff is N days in the past (today − N).
        // Business rule: "Suspended" if GracePeriodEnd < today AND today ≤ GracePeriodEnd + N
        //                Sargable form:              GracePeriodEnd < today AND GracePeriodEnd ≥ today − N  (= suspensionCutoff)
        // It goes BACKWARDS because we're finding the lower bound for GracePeriodEnd:
        // the further in the past GracePeriodEnd is, the more expired the period.
        // Any period with GracePeriodEnd < suspensionCutoff is fully past the suspension window.
        // Also used in the filtered Include below to load only periods that CAN still be current,
        // avoiding pulling full billing history into memory.
        var suspensionCutoff = today.AddDays(-_subscriptionOptions.SuspensionPeriodDays);

        var query = dbContext
            .Tenants.AsSplitQuery()
            .Include(t => t.Subscription)
                .ThenInclude(s => s.Plan)
            .Include(t => t.Subscription)
                .ThenInclude(s => s.Periods.Where(p => p.PeriodStart <= today && p.GracePeriodEnd >= suspensionCutoff))
                    .ThenInclude(p => p.Payments)
            .WhereIf(
                request.SearchTerm,
                t =>
                    t.Name.Contains(request.SearchTerm!)
                    || (t.ContactEmail != null && t.ContactEmail.Contains(request.SearchTerm!))
            )
            .WhereIf(request.SubscriptionPlanId, t => t.Subscription.PlanId == request.SubscriptionPlanId!.Value);

        if (request.SubscriptionStatus.HasValue)
            query = ApplyStatusFilter(query, request.SubscriptionStatus.Value, today, suspensionCutoff);

        query = query.OrderBy(request.OrderBy ?? "created desc", GetAllTenantsQuery.Sorts);

        var paginatedTenants = await query.PageByAsync(request, cancellationToken);

        var tenantDtos = paginatedTenants
            .Items.Select(t => new TenantDto
            {
                Id = t.Id,
                Name = t.Name,
                Description = t.Description,
                ContactEmail = t.ContactEmail,
                ContactPhone = t.ContactPhone,
                Created = t.Created,
                IsVip = t.IsVip,
                Subscription = MapSubscriptionStatus(t.Subscription, today, t.IsVip),
            })
            .ToList();

        var enrichedDtos = await EnrichWithCounts(tenantDtos, cancellationToken);

        return new PaginatedList<TenantDto>(
            enrichedDtos,
            paginatedTenants.TotalCount,
            paginatedTenants.PageNumber,
            paginatedTenants.PageSize
        );
    }

    private SubscriptionStatusDto MapSubscriptionStatus(Subscription subscription, DateOnly today, bool isVip = false)
    {
        var snapshot = subscription.GetStatusSnapshot(_subscriptionOptions.SuspensionPeriodDays, today);

        return new SubscriptionStatusDto
        {
            Status = snapshot.Status,
            AccessLevel = snapshot.AccessLevel,
            Plan = PlanInfoDto.Of(subscription),
            DaysRemaining = snapshot.DaysRemaining,
            IsTrial = snapshot.IsTrial,
            IsVip = isVip,
        };
    }

    // ==================== DB-LEVEL STATUS FILTERING ====================

    /// <summary>
    /// Filters tenants by subscription status. Mirrors domain logic from Subscription.GetStatusSnapshot().
    /// </summary>
    private static IQueryable<Tenant> ApplyStatusFilter(
        IQueryable<Tenant> query,
        SubscriptionStatus status,
        DateOnly today,
        DateOnly suspensionCutoff
    )
    {
        return status switch
        {
            SubscriptionStatus.Active => FilterActive(query, today),
            SubscriptionStatus.Overdue => FilterOverdue(query, today),
            SubscriptionStatus.Suspended => FilterSuspended(query, today, suspensionCutoff),
            SubscriptionStatus.Inactive => FilterInactive(query, today, suspensionCutoff),

            _ => query,
        };
    }

    private static IQueryable<Tenant> FilterActive(IQueryable<Tenant> query, DateOnly today)
    {
        // CancelAtPeriodEnd does not affect Active — tenant remains Active until PeriodEnd.
        return query.Where(t =>
            t.Subscription.Periods.Any(p =>
                p.PeriodStart <= today && today <= p.PeriodEnd && (p.IsTrial || p.Payments.Any())
            )
        );
    }

    private static IQueryable<Tenant> FilterOverdue(IQueryable<Tenant> query, DateOnly today)
    {
        // Cancelled tenants skip Overdue window (clean exit).
        return query.Where(t =>
            !t.Subscription.CancelAtPeriodEnd
            && t.Subscription.Periods.Any(p =>
                p.PeriodEnd < today && today <= p.GracePeriodEnd && p.Payments.Any() && !p.IsTrial
            )
        );
    }

    private static IQueryable<Tenant> FilterSuspended(
        IQueryable<Tenant> query,
        DateOnly today,
        DateOnly suspensionCutoff
    )
    {
        // Cancelled tenants skip Suspended window (clean exit).
        return query.Where(t =>
            !t.Subscription.CancelAtPeriodEnd
            && t.Subscription.Periods.Any(p =>
                p.GracePeriodEnd < today
                && p.GracePeriodEnd >= suspensionCutoff // ↔ today ≤ GracePeriodEnd + N
                && p.Payments.Any()
                && !p.IsTrial
            )
        );
    }

    private static IQueryable<Tenant> FilterInactive(
        IQueryable<Tenant> query,
        DateOnly today,
        DateOnly suspensionCutoff
    )
    {
        return query.Where(t =>
            // Inactive = not in Active window AND not in Overdue/Suspended window.
            !t.Subscription.Periods.Any(p =>
                p.PeriodStart <= today && today <= p.PeriodEnd && (p.IsTrial || p.Payments.Any())
            )
            // AND either clean-cancelled, or outside Overdue/Suspended coverage too.
            && (
                t.Subscription.CancelAtPeriodEnd
                || !t.Subscription.Periods.Any(p =>
                    // p.PeriodStart <= today is implied by p.PeriodEnd < today (PeriodStart ≤ PeriodEnd)
                    p.PeriodEnd < today
                    && p.GracePeriodEnd >= suspensionCutoff // ↔ today ≤ GracePeriodEnd + N: still in window → NOT inactive
                    && p.Payments.Any()
                    && !p.IsTrial
                )
            )
        );
    }

    // ==================== ENRICHMENT (Separate Query from Modifier) ====================

    // DbContext is not thread-safe — counts are fetched sequentially, not in parallel.
    private async Task<List<TenantDto>> EnrichWithCounts(List<TenantDto> items, CancellationToken cancellationToken)
    {
        var tenantIds = items.Select(t => t.Id).ToList();

        var userCounts = await userStatistics.GetUserCountsByTenantsAsync(tenantIds, cancellationToken);

        var storeCounts = await dbContext
            .Stores.Where(s => tenantIds.Contains(s.TenantId))
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);

        // A platform admin has no shop: the tenant filter is lifted to read every row's own.
        var complianceOff = await dbContext
            .TenantSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => tenantIds.Contains(s.TenantId) && !s.ComplianceEnabled)
            .Select(s => s.TenantId)
            .ToListAsync(cancellationToken);

        return
        [
            .. items.Select(tenant =>
                tenant with
                {
                    UserCount = userCounts.GetValueOrDefault(tenant.Id, 0),
                    StoreCount = storeCounts.GetValueOrDefault(tenant.Id, 0),
                    ComplianceEnabled = !complianceOff.Contains(tenant.Id),
                }
            ),
        ];
    }
}
