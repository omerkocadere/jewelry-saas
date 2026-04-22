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
    /// Returns the created user on success.
    /// </summary>
    Task<Result<IUser>> CreateUserAsync(
        string email,
        string password,
        string firstName = "",
        string lastName = "",
        string? phoneNumber = null,
        int? tenantId = null
    );

    /// <summary>
    /// Delete a user by ID.
    /// Used for rollback scenarios (e.g., registration failure after user creation).
    /// </summary>
    Task<Result> DeleteUserAsync(int userId);

    /// <summary>
    /// Delete a user using an already loaded user instance.
    /// Avoids redundant database lookup when user is already fetched.
    /// </summary>
    Task<Result> DeleteUserAsync(IUser user);

    /// <summary>
    /// Add user to a role by user ID.
    /// </summary>
    Task<Result> AddToRoleAsync(int userId, string role);

    /// <summary>
    /// Add an already-loaded user to a role.
    /// Avoids redundant database lookup when the user is already fetched.
    /// </summary>
    Task<Result> AddToRoleAsync(IUser user, string role);

    /// <summary>
    /// Get roles for a user.
    /// </summary>
    Task<IList<string>> GetRolesAsync(int userId);

    /// <summary>
    /// Get roles for multiple users in a single batch query.
    /// Avoids N+1 query problem when loading roles for many users.
    /// Returns dictionary mapping userId to list of role names.
    /// </summary>
    Task<Dictionary<int, IList<string>>> GetRolesForUsersBatchAsync(List<int> userIds);

    /// <summary>
    /// Get user IDs that belong to a specific role.
    /// Used for server-side role filtering in paginated queries.
    /// </summary>
    Task<List<int>> GetUserIdsByRoleAsync(string roleName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a composable, non-materialized IQueryable of user IDs belonging to a specific role.
    /// Use this instead of <see cref="GetUserIdsByRoleAsync"/> when the result will be composed into
    /// a larger EF Core query, to avoid SQL Server's IN-clause 2100-parameter limit.
    /// </summary>
    IQueryable<int> GetUserIdsByRoleQueryable(string roleName);

    /// <summary>
    /// Check if a role exists.
    /// </summary>
    Task<bool> RoleExistsAsync(string role);

    /// <summary>
    /// Create a role if it doesn't exist.
    /// </summary>
    Task<Result> EnsureRoleExistsAsync(string role);

    /// <summary>
    /// Update user profile information.
    /// Returns updated user on success.
    /// </summary>
    Task<Result<IUser>> UpdateUserProfileAsync(
        int userId,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    );

    /// <summary>
    /// Update user profile information using an already loaded user instance.
    /// Avoids redundant database lookup when user is already fetched.
    /// Returns updated user on success.
    /// </summary>
    Task<Result<IUser>> UpdateUserProfileAsync(
        IUser user,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    );

    /// <summary>
    /// Admin resets user password using an already loaded user instance.
    /// Avoids redundant database lookup when user is already fetched.
    /// Updates SecurityStamp to logout user from all devices.
    /// </summary>
    Task<Result> AdminResetPasswordAsync(IUser user, string newPassword);

    /// <summary>
    /// Update user's role using an already loaded user instance.
    /// Avoids redundant database lookup when user is already fetched.
    /// Removes all current roles and assigns new role.
    /// </summary>
    Task<Result> UpdateUserRoleAsync(IUser user, string newRole);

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

    /// <summary>
    /// Builds the impersonation ClaimsPrincipal (with impersonator_id claim) and sets the session cookie.
    /// Combines principal creation and sign-in into a single operation.
    /// </summary>
    /// <param name="userId">Target user to impersonate.</param>
    /// <param name="impersonatorId">SuperAdmin performing the impersonation — stored as a claim for exit flow.</param>
    Task<Result> SignInAsImpersonatedUserAsync(
        int userId,
        int impersonatorId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Signs in an existing user by ID.
    /// Used to restore the original SuperAdmin session when exiting impersonation.
    /// </summary>
    Task<Result> SignInWithIdAsync(int userId, bool isPersistent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates credentials, atomically increments the user's <c>SessionVersion</c>
    /// (invalidating any other active sessions), then signs the user in with a persistent cookie.
    /// Returns failure on invalid credentials or account lockout.
    /// </summary>
    Task<Result> LoginAsync(string email, string password, CancellationToken cancellationToken = default);
}
