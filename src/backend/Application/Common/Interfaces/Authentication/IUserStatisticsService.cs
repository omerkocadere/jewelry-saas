namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Provides read-only user statistics queries for analytics and dashboard scenarios.
/// Separated from <see cref="IUserManager"/> to keep auth/session operations and reporting
/// concerns independent (SRP / ISP).
/// </summary>
/// <remarks>
/// <b>Platform statistics.</b> Every count reads across tenants (<c>AcrossTenants()</c>), deleted accounts left out, so
/// it answers only in the platform scope (the SuperAdmin's dashboard and tenant list) and throws in any other.
/// </remarks>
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
    /// Count every account on the platform, every tenant's and the platform's own.
    /// Used for SuperAdmin dashboard summary statistics.
    /// </summary>
    Task<int> CountAllUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Count the accounts created after a specific date, across the platform.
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
