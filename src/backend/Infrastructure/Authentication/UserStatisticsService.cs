using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Read-only user statistics implementation of <see cref="IUserStatisticsService"/>.
/// Only depends on <see cref="UserManager{TUser}"/> — no session, sign-in, or claim dependencies.
/// <para>
/// <strong>Ambient query filters:</strong> All queries run through <c>UserManager.Users</c>,
/// which is backed by the scoped <c>ApplicationDbContext</c>. Results are automatically
/// filtered by the TenantFilter (tenant isolation) and SoftDelete (excludes deleted users)
/// global query filters. SuperAdmin callers (TenantId == null) receive platform-wide results.
/// </para>
/// </summary>
internal sealed class UserStatisticsService(UserManager<ApplicationUser> userManager) : IUserStatisticsService
{
    public async Task<int> CountUsersByTenantAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        return await userManager.Users.Where(u => u.TenantId == tenantId).CountAsync(cancellationToken);
    }

    public async Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(
        IEnumerable<int> tenantIds,
        CancellationToken cancellationToken = default
    )
    {
        var tenantIdList = tenantIds.ToList();
        if (tenantIdList.Count == 0)
        {
            return [];
        }

        return await userManager
            .Users.Where(u => u.TenantId.HasValue && tenantIdList.Contains(u.TenantId.Value))
            .GroupBy(u => u.TenantId!.Value)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);
    }

    public async Task<int> CountAllUsersAsync(CancellationToken cancellationToken = default)
    {
        return await userManager.Users.CountAsync(cancellationToken);
    }

    public async Task<int> CountUsersCreatedAfterAsync(
        DateTimeOffset date,
        CancellationToken cancellationToken = default
    )
    {
        return await userManager.Users.CountAsync(u => u.Created >= date, cancellationToken);
    }

    public async Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default
    )
    {
        // Soft-deleted users are already excluded by the global SoftDelete query filter.
        var data = await userManager
            .Users.Where(u => u.Created >= since)
            .GroupBy(u => new { u.Created.Year, u.Created.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        return data.ToDictionary(x => (x.Year, x.Month), x => x.Count);
    }
}
