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
    /// Find user by username.
    /// </summary>
    Task<IUser?> FindByUserNameAsync(string userName);

    /// <summary>
    /// Find user by ID.
    /// </summary>
    Task<IUser?> FindByIdAsync(int userId);

    /// <summary>
    /// Create a new user with username, email and password.
    /// Returns the new user's ID on success.
    /// </summary>
    Task<Result<int>> CreateUserAsync(
        string userName,
        string email,
        string password,
        string firstName = "",
        string lastName = ""
    );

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
