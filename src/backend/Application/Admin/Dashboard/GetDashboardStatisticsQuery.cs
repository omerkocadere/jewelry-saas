using System.Globalization;
using KuyumSmart.Application.Platform.Dashboard;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Admin.Dashboard;

/// <summary>
/// Query to retrieve dashboard statistics for SuperAdmin.
/// Cached with 5-minute TTL (no explicit invalidation — TTL-based refresh).
/// </summary>
/// <remarks>
/// The platform's own figures, every tenant's at once: each read of a tenant's rows goes across tenants
/// (<c>AcrossTenants()</c>), which refuses any scope but the platform's — the endpoint is SuperAdmin-only.
/// </remarks>
public sealed record GetDashboardStatisticsQuery : IQuery<DashboardStatisticsDto>, ICacheableQuery
{
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(5);
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.Dashboard];
}

internal sealed class GetDashboardStatisticsQueryHandler(
    IApplicationDbContext dbContext,
    IUserStatisticsService userStatistics,
    TimeProvider timeProvider,
    IOptions<SubscriptionOptions> subscriptionOptions
) : IQueryHandler<GetDashboardStatisticsQuery, DashboardStatisticsDto>
{
    private static readonly CultureInfo TurkishCulture = new("tr-TR");

    public async Task<Result<DashboardStatisticsDto>> Handle(
        GetDashboardStatisticsQuery request,
        CancellationToken cancellationToken
    )
    {
        var suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;
        var now = timeProvider.GetUtcNow();
        var sevenDaysAgo = now.AddDays(-7);
        var thirtyDaysAgo = now.AddDays(-30);
        var twelveMonthsAgo = now.AddMonths(-12);

        // ============================================================
        // Summary Statistics
        // ============================================================

        var tenantStats = await dbContext
            .Tenants.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                NewLast7Days = g.Count(t => t.Created >= sevenDaysAgo),
                NewLast30Days = g.Count(t => t.Created >= thirtyDaysAgo),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var totalStores = await dbContext.Stores.AcrossTenants().AsNoTracking().CountAsync(cancellationToken);

        var totalProducts = await dbContext.Products.AcrossTenants().AsNoTracking().CountAsync(cancellationToken);

        // User statistics from UserManager
        var totalUsers = await userStatistics.CountAllUsersAsync(cancellationToken);
        var newUsersLast7Days = await userStatistics.CountUsersCreatedAfterAsync(sevenDaysAgo, cancellationToken);
        var newUsersLast30Days = await userStatistics.CountUsersCreatedAfterAsync(thirtyDaysAgo, cancellationToken);

        // ============================================================
        // Subscription Health Statistics
        // ============================================================

        var today = DateOnly.FromDateTime(now.DateTime);

        // Load subscriptions with their periods AND payments (domain entities).
        // GetStatusSnapshot checks currentPeriod.Payments.Count — Payments must be included
        // or all non-trial paid subscriptions will appear Inactive.
        // Across tenants for the included payments too: the lift is the whole query's.
        var subscriptions = await dbContext
            .Subscriptions.AcrossTenants()
            .AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.Plan)
            .Include(s => s.Periods)
                .ThenInclude(p => p.Payments)
            .ToListAsync(cancellationToken);

        // Plan distribution — group in-memory over already-loaded entities
        var planCountsDto = subscriptions
            .Where(s => s.Plan is not null)
            .GroupBy(s => new { s.Plan!.Id, s.Plan.Name })
            .Select(g => new PlanCountDto
            {
                PlanId = g.Key.Id,
                PlanName = g.Key.Name,
                Count = g.Count(),
            })
            .OrderBy(p => p.PlanName)
            .ToList();

        // Status distribution — use domain method as single source of truth
        var statusCounts = subscriptions
            .GroupBy(s => s.GetStatusSnapshot(suspensionPeriodDays, today).Status)
            .ToDictionary(g => g.Key, g => g.Count());

        var activeCount = statusCounts.GetValueOrDefault(SubscriptionStatus.Active);
        var overdueCount = statusCounts.GetValueOrDefault(SubscriptionStatus.Overdue);
        var suspendedCount = statusCounts.GetValueOrDefault(SubscriptionStatus.Suspended);
        var inactiveCount = statusCounts.GetValueOrDefault(SubscriptionStatus.Inactive);

        // ============================================================
        // Monthly Chart Data (last 12 months)
        // ============================================================

        var monthlyTenantData = await dbContext
            .Tenants.AsNoTracking()
            .Where(t => t.Created >= twelveMonthsAgo)
            .GroupBy(t => new { t.Created.Year, t.Created.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var monthlyUserData = await userStatistics.GetMonthlyUserRegistrationsAsync(twelveMonthsAgo, cancellationToken);

        // Generate labels for last 12 months - convert to dictionary for consistent handling
        var tenantDataDict = monthlyTenantData.ToDictionary(x => (x.Year, x.Month), x => x.Count);
        var monthlyTenantRegistrations = GenerateMonthlyStatsFromDict(tenantDataDict, now);
        var monthlyUserRegistrations = GenerateMonthlyStatsFromDict(monthlyUserData, now);

        // ============================================================
        // Recent Tenants (last 5)
        // ============================================================

        // Tenants is the platform's own table; the lift is for the store count, a subquery over every tenant's stores.
        var recentTenantIds = await dbContext
            .Tenants.AcrossTenants()
            .AsNoTracking()
            .OrderByDescending(t => t.Created)
            .Take(5)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Created,
                StoreCount = t.Stores.Count,
            })
            .ToListAsync(cancellationToken);

        var tenantIds = recentTenantIds.Select(t => t.Id).ToList();
        var userCounts = await userStatistics.GetUserCountsByTenantsAsync(tenantIds, cancellationToken);

        var recentTenants = recentTenantIds
            .Select(t => new RecentTenantDto
            {
                Id = t.Id,
                Name = t.Name,
                Created = t.Created,
                StoreCount = t.StoreCount,
                UserCount = userCounts.GetValueOrDefault(t.Id, 0),
            })
            .ToList();

        // ============================================================
        // Build Response
        // ============================================================

        return Result.Success(
            new DashboardStatisticsDto
            {
                TotalTenants = tenantStats?.Total ?? 0,
                TotalUsers = totalUsers,
                TotalStores = totalStores,
                TotalProducts = totalProducts,
                NewTenantsLast7Days = tenantStats?.NewLast7Days ?? 0,
                NewTenantsLast30Days = tenantStats?.NewLast30Days ?? 0,
                NewUsersLast7Days = newUsersLast7Days,
                NewUsersLast30Days = newUsersLast30Days,
                ActiveSubscriptions = activeCount,
                OverdueSubscriptions = overdueCount,
                SuspendedSubscriptions = suspendedCount,
                InactiveSubscriptions = inactiveCount,
                PlanCounts = planCountsDto,
                MonthlyTenantRegistrations = monthlyTenantRegistrations,
                MonthlyUserRegistrations = monthlyUserRegistrations,
                RecentTenants = recentTenants,
            }
        );
    }

    private static List<MonthlyStatDto> GenerateMonthlyStatsFromDict(
        Dictionary<(int Year, int Month), int> data,
        DateTimeOffset now
    )
    {
        List<MonthlyStatDto> result = [];

        for (int i = 11; i >= 0; i--)
        {
            var date = now.AddMonths(-i);
            result.Add(
                new MonthlyStatDto
                {
                    Month = date.ToString("MMM yyyy", TurkishCulture),
                    Count = data.GetValueOrDefault((date.Year, date.Month)),
                }
            );
        }

        return result;
    }
}
