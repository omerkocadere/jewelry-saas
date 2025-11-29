using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Implementation of IUserManager using ASP.NET Core Identity.
/// Wraps UserManager and RoleManager for Application layer abstraction.
/// </summary>
internal sealed partial class UserManagerService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    ILogger<UserManagerService> logger
) : IUserManager
{
    public async Task<IUser?> FindByEmailAsync(string email)
    {
        return await userManager.FindByEmailAsync(email);
    }

    public async Task<IUser?> FindByUserNameAsync(string userName)
    {
        return await userManager.FindByNameAsync(userName);
    }

    public async Task<IUser?> FindByIdAsync(int userId)
    {
        return await userManager.FindByIdAsync(userId.ToString());
    }

    public async Task<Result<int>> CreateUserAsync(
        string userName,
        string email,
        string password,
        string firstName = "",
        string lastName = ""
    )
    {
        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
        };

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            LogCreateUserFailed(email, FormatErrors(result.Errors));
            return Result.Failure<int>(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success(user.Id);
    }

    public async Task<Result> AddToRoleAsync(int userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFoundById);
        }

        // Ensure role exists before assigning
        var ensureResult = await EnsureRoleExistsAsync(role);
        if (ensureResult.IsFailure)
        {
            return ensureResult;
        }

        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            LogAddToRoleFailed(userId, role, FormatErrors(result.Errors));
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<IList<string>> GetRolesAsync(int userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return [];
        }

        return await userManager.GetRolesAsync(user);
    }

    public async Task<bool> RoleExistsAsync(string role)
    {
        return await roleManager.RoleExistsAsync(role);
    }

    public async Task<Result> EnsureRoleExistsAsync(string role)
    {
        if (await roleManager.RoleExistsAsync(role))
        {
            return Result.Success();
        }

        var result = await roleManager.CreateAsync(new IdentityRole<int>(role));
        if (!result.Succeeded)
        {
            LogCreateRoleFailed(role, FormatErrors(result.Errors));
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        LogRoleCreated(role);
        return Result.Success();
    }

    /// <summary>
    /// Converts ASP.NET Identity errors to a ValidationError with detailed error information.
    /// </summary>
    private static ValidationError ConvertIdentityErrors(IEnumerable<IdentityError> identityErrors)
    {
        var errors = identityErrors.Select(e => Error.Validation($"Identity.{e.Code}", e.Description)).ToArray();
        return new ValidationError(errors);
    }

    private static string FormatErrors(IEnumerable<IdentityError> errors) =>
        string.Join(", ", errors.Select(e => e.Description));

    // Source-generated logging (no runtime overhead when logging is disabled)
    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to create user {Email}: {Errors}")]
    private partial void LogCreateUserFailed(string email, string errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to add user {UserId} to role {Role}: {Errors}")]
    private partial void LogAddToRoleFailed(int userId, string role, string errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to create role {Role}: {Errors}")]
    private partial void LogCreateRoleFailed(string role, string errors);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created role {Role}")]
    private partial void LogRoleCreated(string role);
}
