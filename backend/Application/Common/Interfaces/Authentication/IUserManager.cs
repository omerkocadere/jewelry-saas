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
}
