namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Abstracts user management operations for the Application layer.
/// Implemented by Infrastructure using ASP.NET Core Identity's UserManager.
/// </summary>
public interface IUserManager
{
    /// <summary>
    /// Find user by email address.
    /// </summary>
    Task<IUser?> FindByEmailAsync(string email);

    /// <summary>
    /// Find user by ID.
    /// </summary>
    Task<IUser?> FindByIdAsync(int userId);

    /// <summary>
    /// Create a new user with email and password.
    /// Email is used as both email and username (Identity API default behavior).
    /// Returns the new user's ID on success.
    /// </summary>
    Task<Result<int>> CreateUserAsync(string email, string password, string firstName = "", string lastName = "");

    /// <summary>
    /// Create a new user with email, password, and tenant association.
    /// Used during registration to create a user belonging to a specific tenant.
    /// Returns the new user's ID on success.
    /// </summary>
    Task<Result<int>> CreateUserWithTenantAsync(
        string email,
        string password,
        int tenantId,
        string firstName = "",
        string lastName = ""
    );

    /// <summary>
    /// Delete a user by ID.
    /// Used for rollback scenarios (e.g., registration failure after user creation).
    /// </summary>
    Task<Result> DeleteUserAsync(int userId);

    /// <summary>
    /// Add user to a role.
    /// </summary>
    Task<Result> AddToRoleAsync(int userId, string role);

    /// <summary>
    /// Get roles for a user.
    /// </summary>
    Task<IList<string>> GetRolesAsync(int userId);

    /// <summary>
    /// Check if a role exists.
    /// </summary>
    Task<bool> RoleExistsAsync(string role);

    /// <summary>
    /// Create a role if it doesn't exist.
    /// </summary>
    Task<Result> EnsureRoleExistsAsync(string role);

    /// <summary>
    /// Update user's tenant association.
    /// Used by SuperAdmin to move users between tenants.
    /// </summary>
    Task<Result> UpdateUserTenantAsync(int userId, int? tenantId);

    /// <summary>
    /// Count users belonging to a specific tenant.
    /// Used for tenant statistics.
    /// </summary>
    Task<int> CountUsersByTenantAsync(int tenantId);

    /// <summary>
    /// Get user counts grouped by tenant ID.
    /// Used for efficient batch tenant statistics.
    /// </summary>
    Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(IEnumerable<int> tenantIds);

    /// <summary>
    /// Count all users in the system (excluding soft-deleted).
    /// Used for SuperAdmin dashboard statistics.
    /// </summary>
    Task<int> CountAllUsersAsync();

    /// <summary>
    /// Count users created after a specific date.
    /// Used for growth statistics (e.g., new users in last 7/30 days).
    /// </summary>
    Task<int> CountUsersCreatedAfterAsync(DateTimeOffset date);

    /// <summary>
    /// Get monthly user registration counts for chart data.
    /// Returns dictionary with (Year, Month) as key and count as value.
    /// </summary>
    Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(DateTimeOffset since);
}
