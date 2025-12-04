using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Implementation of IUserManager using ASP.NET Core Identity.
/// Wraps UserManager and RoleManager for Application layer abstraction.
/// </summary>
internal sealed class UserManagerService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    ILogger<UserManagerService> logger
) : IUserManager
{
    public async Task<IUser?> FindByEmailAsync(string email)
    {
        return await userManager.FindByEmailAsync(email);
    }

    public async Task<IUser?> FindByIdAsync(int userId)
    {
        return await userManager.FindByIdAsync(userId.ToString());
    }

    public async Task<Result<int>> CreateUserAsync(
        string email,
        string password,
        string firstName = "",
        string lastName = ""
    )
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
        };

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            logger.LogError("Failed to create user {Email}: {Errors}", email, FormatErrors(result.Errors));
            return Result.Failure<int>(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success(user.Id);
    }

    public async Task<Result<int>> CreateUserWithTenantAsync(
        string email,
        string password,
        int tenantId,
        string firstName = "",
        string lastName = ""
    )
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
            TenantId = tenantId,
        };

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            logger.LogError(
                "Failed to create user {Email} for tenant {TenantId}: {Errors}",
                email,
                tenantId,
                FormatErrors(result.Errors)
            );
            return Result.Failure<int>(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success(user.Id);
    }

    public async Task<Result> DeleteUserAsync(int userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFoundById);
        }

        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded)
        {
            logger.LogError("Failed to delete user {UserId}: {Errors}", userId, FormatErrors(result.Errors));
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<Result> AddToRoleAsync(int userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFoundById);
        }

        var ensureResult = await EnsureRoleExistsAsync(role);
        if (ensureResult.IsFailure)
        {
            return ensureResult;
        }

        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            logger.LogError(
                "Failed to add user {UserId} to role {Role}: {Errors}",
                userId,
                role,
                FormatErrors(result.Errors)
            );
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
            logger.LogError("Failed to create role {Role}: {Errors}", role, FormatErrors(result.Errors));
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<Result> UpdateUserTenantAsync(int userId, int? tenantId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFoundById);
        }

        user.TenantId = tenantId;
        var result = await userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            logger.LogError("Failed to update tenant for user {UserId}: {Errors}", userId, FormatErrors(result.Errors));
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<int> CountUsersByTenantAsync(int tenantId)
    {
        return await userManager.Users.Where(u => u.TenantId == tenantId && !u.IsDeleted).CountAsync();
    }

    public async Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(IEnumerable<int> tenantIds)
    {
        var tenantIdList = tenantIds.ToList();
        if (tenantIdList.Count == 0)
        {
            return [];
        }

        return await userManager
            .Users.Where(u => u.TenantId.HasValue && tenantIdList.Contains(u.TenantId.Value) && !u.IsDeleted)
            .GroupBy(u => u.TenantId!.Value)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count);
    }

    public async Task<int> CountAllUsersAsync()
    {
        return await userManager.Users.CountAsync(u => !u.IsDeleted);
    }

    public async Task<int> CountUsersCreatedAfterAsync(DateTimeOffset date)
    {
        return await userManager.Users.CountAsync(u => !u.IsDeleted && u.Created >= date);
    }

    public async Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(DateTimeOffset since)
    {
        var data = await userManager
            .Users.Where(u => !u.IsDeleted && u.Created >= since)
            .GroupBy(u => new { u.Created.Year, u.Created.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Count = g.Count(),
            })
            .ToListAsync();

        return data.ToDictionary(x => (x.Year, x.Month), x => x.Count);
    }

    private static ValidationError ConvertIdentityErrors(IEnumerable<IdentityError> identityErrors)
    {
        var errors = identityErrors.Select(e => Error.Validation($"Identity.{e.Code}", e.Description)).ToArray();
        return new ValidationError(errors);
    }

    private static string FormatErrors(IEnumerable<IdentityError> errors) =>
        string.Join("; ", errors.Select(e => $"{e.Code}: {e.Description}"));
}
