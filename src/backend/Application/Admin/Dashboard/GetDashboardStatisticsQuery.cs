using System.Globalization;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Platform.Dashboard;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Admin.Dashboard;

/// <summary>
/// Query to retrieve dashboard statistics for SuperAdmin.
/// Cached with 5-minute TTL (no explicit invalidation — TTL-based refresh).
/// </summary>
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
    private readonly int _suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;

    public async Task<Result<DashboardStatisticsDto>> Handle(
        GetDashboardStatisticsQuery request,
        CancellationToken cancellationToken
    )
    {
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

        var totalStores = await dbContext.Stores.AsNoTracking().CountAsync(s => !s.IsDeleted, cancellationToken);

        var totalProducts = await dbContext.Products.AsNoTracking().CountAsync(p => !p.IsDeleted, cancellationToken);

        // User statistics from UserManager
        var totalUsers = await userStatistics.CountAllUsersAsync(cancellationToken);
        var newUsersLast7Days = await userStatistics.CountUsersCreatedAfterAsync(sevenDaysAgo, cancellationToken);
        var newUsersLast30Days = await userStatistics.CountUsersCreatedAfterAsync(thirtyDaysAgo, cancellationToken);

        // ============================================================
        // Subscription Health Statistics
        // ============================================================

        var today = DateOnly.FromDateTime(now.DateTime);

        // Load active subscriptions with their periods AND payments (domain entities).
        // GetStatusSnapshot checks currentPeriod.Payments.Count — Payments must be included
        // or all non-trial paid subscriptions will appear Inactive.
        var subscriptions = await dbContext
            .Subscriptions.AsNoTracking()
            .Include(s => s.Plan)
            .Include(s => s.Periods)
                .ThenInclude(p => p.Payments)
            .ToListAsync(cancellationToken);

        var activeCount = 0;
        var overdueCount = 0;
        var suspendedCount = 0;
        var inactiveCount = 0;

        var planCounts = new Dictionary<int, (string Name, int Count)>();

        foreach (var subscription in subscriptions)
        {
            if (subscription.Plan is { } plan)
            {
                if (planCounts.TryGetValue(plan.Id, out var entry))
                    planCounts[plan.Id] = (entry.Name, entry.Count + 1);
                else
                    planCounts[plan.Id] = (plan.Name, 1);
            }

            // Use domain method for status calculation (DRY - single source of truth)
            var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, today);
            var status = snapshot.Status;

            // Count by status
            switch (status)
            {
                case SubscriptionStatus.Active:
                    activeCount++;
                    break;
                case SubscriptionStatus.Overdue:
                    overdueCount++;
                    break;
                case SubscriptionStatus.Suspended:
                    suspendedCount++;
                    break;
                case SubscriptionStatus.Inactive:
                    inactiveCount++;
                    break;
            }
        }

        var planCountsDto = planCounts
            .Select(kvp => new PlanCountDto
            {
                PlanId = kvp.Key,
                PlanName = kvp.Value.Name,
                Count = kvp.Value.Count,
            })
            .OrderBy(p => p.PlanName)
            .ToList();

        // ============================================================
        // Monthly Chart Data (last 12 months)
        // ============================================================

        var monthlyTenantData = await dbContext
            .Tenants.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(t => !t.IsDeleted && t.Created >= twelveMonthsAgo)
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

        var recentTenantIds = await dbContext
            .Tenants.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(t => !t.IsDeleted)
            .OrderByDescending(t => t.Created)
            .Take(5)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Created,
                StoreCount = t.Stores.Count(s => !s.IsDeleted),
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
        var turkishCulture = new CultureInfo("tr-TR");
        List<MonthlyStatDto> result = [];

        for (int i = 11; i >= 0; i--)
        {
            var date = now.AddMonths(-i);
            var year = date.Year;
            var month = date.Month;

            data.TryGetValue((year, month), out var count);

            result.Add(new MonthlyStatDto { Month = date.ToString("MMM yyyy", turkishCulture), Count = count });
        }

        return result;
    }
}
