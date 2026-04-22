namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Provides read-only user statistics queries for analytics and dashboard scenarios.
/// Separated from <see cref="IUserManager"/> to keep auth/session operations and reporting
/// concerns independent (SRP / ISP).
/// <para>
/// <strong>Ambient query filters:</strong> All results are subject to the EF Core global query
/// filters active on the current <c>ApplicationDbContext</c> — specifically the TenantFilter
/// (scopes to current user's tenant when <c>TenantId != null</c>) and the SoftDelete filter
/// (excludes deleted users). Callers running under a SuperAdmin context (TenantId == null)
/// receive platform-wide counts; tenant-scoped callers receive counts for their tenant only.
/// </para>
/// </summary>
public interface IUserStatisticsService
{
    /// <summary>
    /// Count users belonging to a specific tenant.
    /// </summary>
    Task<int> CountUsersByTenantAsync(int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get user counts grouped by tenant ID in a single batch query.
    /// Avoids N+1 when enriching paginated tenant lists.
    /// </summary>
    Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(
        IEnumerable<int> tenantIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Count all users visible in the current query-filter context (excluding soft-deleted).
    /// Under a SuperAdmin context this returns the platform-wide user count.
    /// Used for SuperAdmin dashboard summary statistics.
    /// </summary>
    Task<int> CountAllUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Count users created after a specific date in the current query-filter context.
    /// Used for growth statistics (e.g., new users in last 7/30 days).
    /// </summary>
    Task<int> CountUsersCreatedAfterAsync(DateTimeOffset date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get monthly user registration counts for chart data.
    /// Returns a dictionary keyed by (Year, Month).
    /// </summary>
    Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default
    );
}
