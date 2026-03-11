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
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);
        var suspensionPeriodDays = _subscriptionOptions.SuspensionPeriodDays;

        // Build query with filtered eager loading
        // Load ALL periods - filtering happens in memory with GetCurrentStatus
        var query = dbContext
            .Tenants.Include(t => t.Subscriptions.Where(s => s.EndedAt == null))
                .ThenInclude(s => s.Periods) // ✅ Load ALL periods, not just latest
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
            query = query.Where(t =>
                t.Subscriptions.Any(s => s.EndedAt == null && s.Plan == request.SubscriptionPlan.Value)
            );
        }

        // Filter by subscription status
        if (request.SubscriptionStatus.HasValue)
        {
            query = ApplyStatusFilter(query, request.SubscriptionStatus.Value, today, suspensionPeriodDays);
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
                Subscription = MapSubscriptionStatus(
                    t.Subscriptions.FirstOrDefault(), // No sorting needed - unique constraint ensures max 1 active subscription
                    today
                ),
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
        int suspensionPeriodDays
    )
    {
        return status switch
        {
            SubscriptionStatus.Active => query.Where(t =>
                t.Subscriptions.Any(s =>
                    s.EndedAt == null
                    && s.Periods.Any(p =>
                        p.PeriodStart <= today && today <= p.PeriodEnd && (p.Payments.Any() || p.IsTrial)
                    )
                )
            ),

            SubscriptionStatus.Overdue => query.Where(t =>
                t.Subscriptions.Any(s =>
                    s.EndedAt == null
                    && s.Periods.Any(p =>
                        p.PeriodEnd < today && today <= p.GracePeriodEnd && p.Payments.Any() && !p.IsTrial
                    )
                )
            ),

            SubscriptionStatus.Suspended => query.Where(t =>
                t.Subscriptions.Any(s =>
                    s.EndedAt == null
                    && s.Periods.Any(p =>
                        p.GracePeriodEnd < today
                        && today <= p.GracePeriodEnd.AddDays(suspensionPeriodDays)
                        && p.Payments.Any()
                        && !p.IsTrial
                    )
                )
            ),

            SubscriptionStatus.Inactive => query.Where(t =>
                // No active subscription
                !t.Subscriptions.Any(s => s.EndedAt == null)
                // OR manually ended
                || t.Subscriptions.Any(s => s.EndedAt != null && today >= s.EndedAt)
                // OR active subscription exists but no valid period coverage
                || (
                    t.Subscriptions.Any(s => s.EndedAt == null)
                    && !t.Subscriptions.Any(s =>
                        s.EndedAt == null
                        && s.Periods.Any(p =>
                            p.PeriodStart <= today
                            && today <= p.GracePeriodEnd.AddDays(suspensionPeriodDays)
                            && (p.Payments.Any() || p.IsTrial)
                        )
                    )
                )
            ),

            _ => query,
        };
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
