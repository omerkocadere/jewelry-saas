using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Read-only user statistics implementation of <see cref="IUserStatisticsService"/>.
/// No session, sign-in, or claim dependencies.
/// </summary>
/// <remarks>
/// Every count reads <see cref="Accounts"/>, every tenant's accounts with deleted ones left out, so the service answers
/// in the platform scope and throws in any other (<c>AcrossTenants()</c>).
/// </remarks>
internal sealed class UserStatisticsService(ApplicationDbContext dbContext) : IUserStatisticsService
{
    private IQueryable<ApplicationUser> Accounts => dbContext.Users.AcrossTenants();

    public async Task<int> CountUsersByTenantAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        return await Accounts.Where(u => u.TenantId == tenantId).CountAsync(cancellationToken);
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

        return await Accounts
            .Where(u => u.TenantId.HasValue && tenantIdList.Contains(u.TenantId.Value))
            .GroupBy(u => u.TenantId!.Value)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);
    }

    public async Task<int> CountAllUsersAsync(CancellationToken cancellationToken = default)
    {
        return await Accounts.CountAsync(cancellationToken);
    }

    public async Task<int> CountUsersCreatedAfterAsync(
        DateTimeOffset date,
        CancellationToken cancellationToken = default
    )
    {
        return await Accounts.CountAsync(u => u.Created >= date, cancellationToken);
    }

    public async Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default
    )
    {
        // Soft-deleted users are already excluded by the global SoftDelete query filter.
        var data = await Accounts
            .Where(u => u.Created >= since)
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
