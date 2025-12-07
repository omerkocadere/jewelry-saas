using System.Globalization;

namespace KuyumSmart.Application.Admin.Dashboard;

/// <summary>
/// Query to retrieve dashboard statistics for SuperAdmin.
/// </summary>
public record GetDashboardStatisticsQuery : IQuery<DashboardStatisticsDto>;

public class GetDashboardStatisticsQueryHandler(
    IApplicationDbContext dbContext,
    IUserManager userManager,
    TimeProvider timeProvider
) : IQueryHandler<GetDashboardStatisticsQuery, DashboardStatisticsDto>
{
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
            .IgnoreQueryFilters()
            .Where(t => !t.IsDeleted)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Count(t => t.IsActive),
                Inactive = g.Count(t => !t.IsActive),
                NewLast7Days = g.Count(t => t.Created >= sevenDaysAgo),
                NewLast30Days = g.Count(t => t.Created >= thirtyDaysAgo),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var totalStores = await dbContext
            .Stores.AsNoTracking()
            .IgnoreQueryFilters()
            .CountAsync(s => !s.IsDeleted, cancellationToken);

        var totalProducts = await dbContext
            .Products.AsNoTracking()
            .IgnoreQueryFilters()
            .CountAsync(p => !p.IsDeleted, cancellationToken);

        // User statistics from UserManager
        var totalUsers = await userManager.CountAllUsersAsync();
        var newUsersLast7Days = await userManager.CountUsersCreatedAfterAsync(sevenDaysAgo);
        var newUsersLast30Days = await userManager.CountUsersCreatedAfterAsync(thirtyDaysAgo);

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

        var monthlyUserData = await userManager.GetMonthlyUserRegistrationsAsync(twelveMonthsAgo);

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
                t.IsActive,
                t.Created,
                StoreCount = t.Stores.Count(s => !s.IsDeleted),
            })
            .ToListAsync(cancellationToken);

        var tenantIds = recentTenantIds.Select(t => t.Id).ToList();
        var userCounts = await userManager.GetUserCountsByTenantsAsync(tenantIds);

        var recentTenants = recentTenantIds
            .Select(t => new RecentTenantDto
            {
                Id = t.Id,
                Name = t.Name,
                IsActive = t.IsActive,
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
                ActiveTenants = tenantStats?.Active ?? 0,
                InactiveTenants = tenantStats?.Inactive ?? 0,
                TotalUsers = totalUsers,
                TotalStores = totalStores,
                TotalProducts = totalProducts,
                NewTenantsLast7Days = tenantStats?.NewLast7Days ?? 0,
                NewTenantsLast30Days = tenantStats?.NewLast30Days ?? 0,
                NewUsersLast7Days = newUsersLast7Days,
                NewUsersLast30Days = newUsersLast30Days,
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
        var result = new List<MonthlyStatDto>();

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
