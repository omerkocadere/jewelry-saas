using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Implementation of IUserManager using ASP.NET Core Identity.
/// Wraps UserManager and RoleManager for Application layer abstraction.
/// </summary>
internal sealed partial class UserManagerService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    ApplicationDbContext dbContext,
    ILogger<UserManagerService> logger
) : IUserManager
{
    public async Task<IUser?> FindByEmailAsync(string email)
    {
        // SoftDelete filter active — deleted users are invisible by default.
        // TenantFilter: when CurrentTenantId is null the filter is already a no-op,
        // so no explicit bypass is needed for typical unauthenticated call sites.
        // Callers in authenticated/impersonation contexts must use dbContext directly
        // with IgnoreQueryFilters(["TenantFilter"]) if cross-tenant lookup is required.
        // Uses NormalizedUserName (UserNameIndex = UNIQUE) rather than NormalizedEmail
        // (EmailIndex = non-unique) — consistent with IsEmailTakenAsync. In this system
        // UserName == Email so NormalizeName and NormalizeEmail produce identical output.
        var normalizedUserName = userManager.NormalizeName(email);
        return await dbContext.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName);
    }

    public async Task<IUser?> FindByIdAsync(int userId)
    {
        // Uses dbContext.Users so EF Core named query filters apply automatically:
        // - "SoftDelete"  → excludes soft-deleted users (ISoftDeletable)
        // - "TenantFilter" → scopes results to the current tenant (IMayBelongToTenant);
        //                    bypassed when CurrentTenantId is null (SuperAdmin)
        return await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
    }

    public async Task<Result<IUser>> CreateUserAsync(
        string email,
        string password,
        string firstName = "",
        string lastName = "",
        string? phoneNumber = null,
        int? tenantId = null,
        int? storeId = null
    )
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
            PhoneNumber = phoneNumber,
            TenantId = tenantId, // null for SuperAdmin users; must not be coerced to 0
            StoreId = storeId, // null for TenantAdmin; set for StoreStaff / StockOfficer
        };

        if (await IsEmailTakenAsync(email))
        {
            return Result.Failure<IUser>(UserErrors.EmailAlreadyInUse);
        }

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            return Result.Failure<IUser>(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success<IUser>(user);
    }

    public async Task<Result> DeleteUserAsync(int userId)
    {
        // Use dbContext (not userManager.FindByIdAsync) so EF Core named filters
        // (SoftDelete + TenantFilter) are respected, preventing cross-tenant operations.
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        return await DeleteUserAsync(user);
    }

    public async Task<Result> DeleteUserAsync(IUser user)
    {
        if (user is not ApplicationUser appUser)
        {
            return Result.Failure(UserErrors.InvalidUserType);
        }

        var result = await userManager.DeleteAsync(appUser);

        if (!result.Succeeded)
        {
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<Result> SetUserStoreAsync(IUser user, int? storeId)
    {
        if (user is not ApplicationUser appUser)
            return Result.Failure(UserErrors.InvalidUserType);

        appUser.StoreId = storeId;
        var result = await userManager.UpdateAsync(appUser);

        return result.Succeeded ? Result.Success() : Result.Failure(ConvertIdentityErrors(result.Errors));
    }

    public async Task<Result> AddToRoleAsync(int userId, string role)
    {
        // Use dbContext (not userManager.FindByIdAsync) so EF Core named filters
        // (SoftDelete + TenantFilter) are respected, preventing cross-tenant operations.
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        var ensureResult = await EnsureRoleExistsAsync(role);
        if (ensureResult.IsFailure)
        {
            return ensureResult;
        }

        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<Result> AddToRoleAsync(IUser user, string role)
    {
        if (user is not ApplicationUser appUser)
            return Result.Failure(UserErrors.InvalidUserType);

        var ensureResult = await EnsureRoleExistsAsync(role);
        if (ensureResult.IsFailure)
            return ensureResult;

        var result = await userManager.AddToRoleAsync(appUser, role);
        if (!result.Succeeded)
        {
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<IList<string>> GetRolesAsync(int userId)
    {
        // Use dbContext (not userManager.FindByIdAsync) so EF Core named filters
        // (SoftDelete + TenantFilter) are respected, preventing cross-tenant data exposure.
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return [];
        }

        return await userManager.GetRolesAsync(user);
    }

    public async Task<Dictionary<int, IList<string>>> GetRolesForUsersBatchAsync(List<int> userIds)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        // Batch query using DbContext to access UserRoles and Roles tables
        // Generates efficient JOIN query avoiding N+1 problem
        var userRolesList = await dbContext
            .UserRoles.Where(ur => userIds.Contains(ur.UserId))
            .Join(dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, RoleName = r.Name })
            .ToListAsync();

        // Group by UserId and convert to dictionary
        // IdentityRole.Name is string? — filter nulls to avoid empty-string entries
        // that would silently break downstream Contains("TenantAdmin") checks.
        var result = userRolesList
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => (IList<string>)[.. g.Where(x => x.RoleName is not null).Select(x => x.RoleName!)]
            );

        return result;
    }

    public async Task<List<int>> GetUserIdsByRoleAsync(string roleName, CancellationToken cancellationToken = default)
    {
        var role = await roleManager.FindByNameAsync(roleName);
        if (role is null)
            return [];

        return await dbContext
            .UserRoles.Where(ur => ur.RoleId == role.Id)
            .Select(ur => ur.UserId)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<int>> GetTenantAdminsAndTargetStoreOfficersAsync(
        int targetStoreId,
        CancellationToken ct = default
    )
    {
        var adminIds = GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var officerIds = GetUserIdsByRoleQueryable(Roles.StockOfficer);

        // No explicit tenant filter: the global TenantFilter already scopes dbContext.Users to the
        // current tenant, so TenantAdmins resolve to this tenant's admins automatically.
        return await dbContext
            .Users.Where(u => adminIds.Contains(u.Id) || (officerIds.Contains(u.Id) && u.StoreId == targetStoreId))
            .Select(u => u.Id)
            .ToListAsync(ct);
    }

    public IQueryable<int> GetUserIdsByRoleQueryable(string roleName)
    {
        ArgumentNullException.ThrowIfNull(roleName);
        var normalizedName = roleManager.KeyNormalizer.NormalizeName(roleName) ?? roleName.ToUpperInvariant();
        return dbContext
            .UserRoles.Join(dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.NormalizedName })
            .Where(x => x.NormalizedName == normalizedName)
            .Select(x => x.UserId);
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
            return Result.Failure(ConvertIdentityErrors(result.Errors));
        }

        return Result.Success();
    }

    public async Task<Result<IUser>> UpdateUserProfileAsync(
        int userId,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    )
    {
        // Use dbContext (not userManager.FindByIdAsync) so EF Core named filters
        // (SoftDelete + TenantFilter) are respected, preventing cross-tenant operations.
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return Result.Failure<IUser>(UserErrors.NotFound(userId));
        }

        return await UpdateUserProfileAsync(user, firstName, lastName, phoneNumber, email, preferredLanguage);
    }

    public async Task<Result<IUser>> UpdateUserProfileAsync(
        IUser user,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    )
    {
        if (user is not ApplicationUser appUser)
        {
            return Result.Failure<IUser>(UserErrors.InvalidUserType);
        }

        // Track if email changed (requires SecurityStamp update)
        var emailChanged = !string.Equals(appUser.Email, email, StringComparison.OrdinalIgnoreCase);

        // Check if email is already in use by another user
        if (emailChanged)
        {
            if (await IsEmailTakenAsync(email, excludeUserId: appUser.Id))
            {
                return Result.Failure<IUser>(UserErrors.EmailAlreadyInUse);
            }

            // Directly mutate Email and UserName so that the final UpdateAsync call
            // normalizes both fields and persists all changes in a single round-trip.
            // This prevents the partial-write invariant violation that would occur if
            // SetEmailAsync persisted successfully but SetUserNameAsync then failed,
            // leaving Email != UserName. SecurityStamp is bumped manually to invalidate
            // existing sessions when the email (login identity) changes.
            appUser.Email = email;
            appUser.UserName = email;
            appUser.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        // Update profile fields
        appUser.FirstName = firstName;
        appUser.LastName = lastName;
        appUser.PhoneNumber = phoneNumber;
        if (preferredLanguage is not null)
        {
            appUser.PreferredLanguage = preferredLanguage;
        }

        // Update other fields (FirstName, LastName, PhoneNumber)
        var result = await userManager.UpdateAsync(appUser);

        if (!result.Succeeded)
        {
            return Result.Failure<IUser>(ConvertIdentityErrors(result.Errors));
        }

        return appUser;
    }

    public async Task<Result> AdminResetPasswordAsync(IUser user, string newPassword)
    {
        if (user is not ApplicationUser appUser)
        {
            return Result.Failure(UserErrors.InvalidUserType);
        }

        // Generate password reset token (same as forgot password flow)
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(appUser);

        // Reset password using the token
        var resetResult = await userManager.ResetPasswordAsync(appUser, resetToken, newPassword);

        if (!resetResult.Succeeded)
        {
            LogResetPasswordFailed(appUser.Id, FormatErrors(resetResult.Errors));
            return Result.Failure(UserErrors.AdminPasswordResetFailed);
        }

        return Result.Success();
    }

    public async Task<Result> UpdateUserRoleAsync(IUser user, string newRole)
    {
        if (user is not ApplicationUser appUser)
        {
            return Result.Failure(UserErrors.InvalidUserType);
        }

        // Ensure the target role exists before removing current roles, so we never
        // leave the user role-less because the target role row was missing.
        var ensureResult = await EnsureRoleExistsAsync(newRole);
        if (ensureResult.IsFailure)
            return ensureResult;

        // Get current roles
        var currentRoles = await userManager.GetRolesAsync(appUser);

        if (currentRoles.Contains(newRole))
        {
            // Already has the role, no change needed
            return Result.Success();
        }

        // Add the new role BEFORE removing old ones.
        // This prevents a role-less user if the subsequent remove fails due to a transient
        // DB error: on failure the user retains their old roles rather than having no role at all.
        var addResult = await userManager.AddToRoleAsync(appUser, newRole);
        if (!addResult.Succeeded)
        {
            LogAddRoleFailed(appUser.Id, FormatErrors(addResult.Errors));
            return Result.Failure(UserErrors.RoleAssignmentFailed);
        }

        // Remove all prior roles after the new one is safely committed.
        if (currentRoles.Count > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(appUser, currentRoles);
            if (!removeResult.Succeeded)
            {
                LogRemoveRolesFailed(appUser.Id, FormatErrors(removeResult.Errors));
                return Result.Failure(UserErrors.RoleRemovalFailed);
            }
        }

        return Result.Success();
    }

    public async Task<bool> IsLastTenantAdminAsync(int? tenantId, CancellationToken cancellationToken = default)
    {
        var tenantAdminSubquery = GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var count = await dbContext.Users.CountAsync(
            u => u.TenantId == tenantId && tenantAdminSubquery.Contains(u.Id),
            cancellationToken
        );
        return count <= 1;
    }

    /// <summary>
    /// Checks whether the given email is already registered (including soft-deleted accounts).
    /// Uses NormalizedUserName for the lookup: UserNameIndex is UNIQUE (vs EmailIndex which is
    /// non-unique), so the query hits the unique index directly. In this system UserName == Email,
    /// so NormalizeName(email) and NormalizeEmail(email) produce identical results.
    /// IgnoreQueryFilters() bypasses SoftDelete + TenantFilter so that soft-deleted users'
    /// email addresses remain unavailable for re-registration or re-use.
    /// </summary>
    public async Task<bool> IsEmailTakenAsync(
        string email,
        int? excludeUserId = null,
        CancellationToken cancellationToken = default
    )
    {
        var normalizedUserName = userManager.NormalizeName(email);
        return await dbContext
            .Users.IgnoreQueryFilters()
            .AnyAsync(
                u =>
                    u.NormalizedUserName == normalizedUserName
                    && (excludeUserId == null || u.Id != excludeUserId.Value),
                cancellationToken
            );
    }

    #region Identity Error Helpers

    /// <summary>
    /// Maps ASP.NET Identity errors to a single domain <see cref="Error"/>.
    /// Identity errors are pre-formatted by the runtime (e.g. "Email 'x' is already taken.")
    /// and do not carry field metadata suitable for ValidationFailure, so they are represented
    /// as singleton validation errors. Multiple identity errors are concatenated; in practice
    /// FluentValidation validators catch most invalid input before Identity is reached, so
    /// only one meaningful identity error should occur at a time.
    /// </summary>
    private static Error ConvertIdentityErrors(IEnumerable<IdentityError> identityErrors)
    {
        var errors = identityErrors.ToList();
        var first = errors.FirstOrDefault();
        return first is not null
            ? Error.Validation($"Identity.{first.Code}", FormatErrors(errors))
            : Error.Failure("Identity.UnknownError", "An unknown identity error occurred.");
    }

    private static string FormatErrors(IEnumerable<IdentityError> errors) =>
        string.Join("; ", errors.Select(e => $"{e.Code}: {e.Description}"));

    [LoggerMessage(LogLevel.Error, "Failed to reset password for user {UserId}: {Errors}")]
    private partial void LogResetPasswordFailed(int userId, string errors);

    [LoggerMessage(LogLevel.Error, "Failed to remove roles from user {UserId}: {Errors}")]
    private partial void LogRemoveRolesFailed(int userId, string errors);

    [LoggerMessage(LogLevel.Error, "Failed to add role to user {UserId}: {Errors}")]
    private partial void LogAddRoleFailed(int userId, string errors);

    #endregion
}
