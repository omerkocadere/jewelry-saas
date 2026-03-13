using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Tenants.GetAll;

public record GetAllTenantsQuery : QueryParamsBase, IQuery<PaginatedList<TenantDto>>
{
    public SubscriptionPlan? SubscriptionPlan { get; init; }
    public SubscriptionStatus? SubscriptionStatus { get; init; }
}

public class GetAllTenantsQueryHandler(
    IApplicationDbContext dbContext,
    IUserManager userManager,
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
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // suspensionCutoff is N days in the past (today − N).
        // Business rule: "Suspended" if GracePeriodEnd < today AND today ≤ GracePeriodEnd + N
        //                Sargable form:              GracePeriodEnd < today AND GracePeriodEnd ≥ today − N  (= suspensionCutoff)
        // It goes BACKWARDS because we're finding the lower bound for GracePeriodEnd:
        // the further in the past GracePeriodEnd is, the more expired the period.
        // Any period with GracePeriodEnd < suspensionCutoff is fully past the suspension window.
        // Also used in the filtered Include below to load only periods that CAN still be current,
        // avoiding pulling full billing history into memory.
        var suspensionCutoff = today.AddDays(-_subscriptionOptions.SuspensionPeriodDays);

        // Build query with filtered eager loading
        var query = dbContext
            .Tenants.Include(t => t.Subscription!)
                .ThenInclude(s => s.Periods.Where(p => p.PeriodStart <= today && p.GracePeriodEnd >= suspensionCutoff))
                    .ThenInclude(p => p.Payments)
            .WhereIf(
                request.SearchTerm,
                t =>
                    t.Name.Contains(request.SearchTerm!)
                    || (t.ContactEmail != null && t.ContactEmail.Contains(request.SearchTerm!))
            );

        // ==================== DB-LEVEL SUBSCRIPTION FILTERS ====================
        // Filter by subscription plan
        if (request.SubscriptionPlan.HasValue)
        {
            query = query.Where(t => t.Subscription != null && t.Subscription.Plan == request.SubscriptionPlan.Value);
        }

        // Filter by subscription status
        if (request.SubscriptionStatus.HasValue)
        {
            query = ApplyStatusFilter(query, request.SubscriptionStatus.Value, today, suspensionCutoff);
        }

        // Apply ordering
        query = query.OrderBy(request.OrderBy ?? "Created desc");

        // Paginate at DB level (AFTER filtering)
        var paginatedTenants = await query.PageByAsync(request);

        // Map to DTOs
        var tenantDtos = paginatedTenants
            .Items.Select(t => new TenantDto
            {
                Id = t.Id,
                Name = t.Name,
                Description = t.Description,
                ContactEmail = t.ContactEmail,
                ContactPhone = t.ContactPhone,
                Created = t.Created,
                Subscription = MapSubscriptionStatus(t.Subscription, today),
            })
            .ToList();

        // Enrich with user and store counts (only for current page)
        var enrichedDtos = await EnrichWithCounts(tenantDtos, cancellationToken);

        // Return paginated result (filtering already applied at DB level)
        return new PaginatedList<TenantDto>(
            enrichedDtos,
            paginatedTenants.TotalCount,
            paginatedTenants.PageNumber,
            paginatedTenants.PageSize
        );
    }

    private SubscriptionStatusDto? MapSubscriptionStatus(Subscription? subscription, DateOnly today)
    {
        if (subscription is null)
            return null;

        var snapshot = subscription.GetStatusSnapshot(_subscriptionOptions.SuspensionPeriodDays, today);

        return new SubscriptionStatusDto
        {
            Status = snapshot.Status,
            AccessLevel = snapshot.AccessLevel,
            Plan = subscription.Plan,
            DaysRemaining = snapshot.DaysRemaining,
            IsTrial = snapshot.IsTrial,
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
            t.Subscription != null
            && t.Subscription.Periods.Any(p =>
                p.PeriodStart <= today && today <= p.PeriodEnd && (p.IsTrial || p.Payments.Any())
            )
        );
    }

    private static IQueryable<Tenant> FilterOverdue(IQueryable<Tenant> query, DateOnly today)
    {
        // Cancelled tenants skip Overdue window (clean exit).
        return query.Where(t =>
            t.Subscription != null
            && !t.Subscription.CancelAtPeriodEnd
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
            t.Subscription != null
            && !t.Subscription.CancelAtPeriodEnd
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
            // Inactive = no subscription, OR not in Active window AND not in Overdue/Suspended window.
            t.Subscription == null
            || (
                // Not in Active coverage.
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
            )
        );
    }

    // ==================== ENRICHMENT (Separate Query from Modifier) ====================

    /// <summary>
    /// Enriches tenant DTOs with user and store counts.
    /// Efficient: Separate queries for counts avoid loading full Store/User entities.
    /// Pattern: Martin Fowler's "Separate Query" - fetch only what you need (count vs full entities).
    /// NOTE: Queries are sequential (not parallel) because DbContext is not thread-safe.
    /// </summary>
    private async Task<List<TenantDto>> EnrichWithCounts(List<TenantDto> items, CancellationToken cancellationToken)
    {
        var tenantIds = items.Select(t => t.Id).ToList();

        // Sequential queries (DbContext is not thread-safe)
        var userCounts = await userManager.GetUserCountsByTenantsAsync(tenantIds);

        var storeCounts = await dbContext
            .Stores.Where(s => tenantIds.Contains(s.TenantId))
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);

        return
        [
            .. items.Select(tenant =>
                tenant with
                {
                    UserCount = userCounts.GetValueOrDefault(tenant.Id, 0),
                    StoreCount = storeCounts.GetValueOrDefault(tenant.Id, 0),
                }
            ),
        ];
    }
}
