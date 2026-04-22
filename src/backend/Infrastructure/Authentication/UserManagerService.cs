using System.Security.Claims;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Implementation of IUserManager using ASP.NET Core Identity.
/// Wraps UserManager and RoleManager for Application layer abstraction.
/// </summary>
internal sealed partial class UserManagerService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    ApplicationDbContext dbContext,
    ILogger<UserManagerService> logger,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsPrincipalFactory,
    SignInManager<ApplicationUser> signInManager
) : IUserManager
{
    /// <summary>
    /// Dummy hash used to equalize response time when the email is not found.
    /// Computed from the DI-registered <see cref="IPasswordHasher{TUser}"/> so the
    /// PBKDF2 iteration count matches the count embedded in real user hashes — including
    /// any custom <see cref="PasswordHasherOptions.IterationCount"/> set at startup.
    /// Using a fresh <c>new PasswordHasher&lt;TUser&gt;()</c> would silently re-introduce
    /// timing divergence if <see cref="PasswordHasherOptions"/> are customized in the future.
    /// </summary>
    private readonly string _dummyPasswordHash = userManager.PasswordHasher.HashPassword(
        new ApplicationUser(),
        "dummy-sentinel-ks-v1"
    );

    public async Task<IUser?> FindByEmailAsync(string email)
    {
        return await userManager.FindByEmailAsync(email);
    }

    public async Task<IUser?> FindByIdAsync(int userId)
    {
        return await userManager.FindByIdAsync(userId.ToString());
    }

    public async Task<Result<IUser>> CreateUserAsync(
        string email,
        string password,
        string firstName = "",
        string lastName = "",
        string? phoneNumber = null,
        int? tenantId = null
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
        };

        var existingUser = await userManager
            .Users.IgnoreQueryFilters(["TenantFilter"])
            .FirstOrDefaultAsync(u => u.UserName == email);
        if (existingUser is not null)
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
        var user = await userManager.FindByIdAsync(userId.ToString());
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

    public async Task<Result> AddToRoleAsync(int userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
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
        var user = await userManager.FindByIdAsync(userId.ToString());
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
        var result = userRolesList
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IList<string>)[.. g.Select(x => x.RoleName ?? string.Empty)]);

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
        var user = await userManager.FindByIdAsync(userId.ToString());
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
            var existingUser = await userManager
                .Users.IgnoreQueryFilters(["TenantFilter"])
                .FirstOrDefaultAsync(u => u.UserName == email && u.Id != appUser.Id);
            if (existingUser is not null)
            {
                return Result.Failure<IUser>(UserErrors.EmailAlreadyInUse);
            }

            // Update email if changed using UserManager methods
            // SetEmailAsync automatically:
            // - Sets Email and NormalizedEmail
            // - Updates SecurityStamp (invalidates tokens)
            var emailResult = await userManager.SetEmailAsync(appUser, email);
            if (!emailResult.Succeeded)
            {
                return Result.Failure<IUser>(ConvertIdentityErrors(emailResult.Errors));
            }

            // SetUserNameAsync automatically sets UserName and NormalizedUserName
            var usernameResult = await userManager.SetUserNameAsync(appUser, email);
            if (!usernameResult.Succeeded)
            {
                return Result.Failure<IUser>(ConvertIdentityErrors(usernameResult.Errors));
            }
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

        // Get current roles
        var currentRoles = await userManager.GetRolesAsync(appUser);

        if (currentRoles.Contains(newRole))
        {
            // Already has the role, no change needed
            return Result.Success();
        }

        // Remove all current roles
        if (currentRoles.Count > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(appUser, currentRoles);
            if (!removeResult.Succeeded)
            {
                LogRemoveRolesFailed(appUser.Id, FormatErrors(removeResult.Errors));
                return Result.Failure(UserErrors.RoleRemovalFailed);
            }
        }

        // Add new role
        var addResult = await userManager.AddToRoleAsync(appUser, newRole);
        if (!addResult.Succeeded)
        {
            LogAddRoleFailed(appUser.Id, FormatErrors(addResult.Errors));
            return Result.Failure(UserErrors.RoleAssignmentFailed);
        }

        return Result.Success();
    }

    #region User Statistics Methods

    public async Task<int> CountUsersByTenantAsync(int tenantId)
    {
        return await userManager.Users.Where(u => u.TenantId == tenantId).CountAsync();
    }

    public async Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(IEnumerable<int> tenantIds)
    {
        var tenantIdList = tenantIds.ToList();
        if (tenantIdList.Count == 0)
        {
            return [];
        }

        return await userManager
            .Users.Where(u => u.TenantId.HasValue && tenantIdList.Contains(u.TenantId.Value))
            .GroupBy(u => u.TenantId!.Value)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count);
    }

    public async Task<int> CountAllUsersAsync()
    {
        return await userManager.Users.CountAsync();
    }

    public async Task<int> CountUsersCreatedAfterAsync(DateTimeOffset date)
    {
        return await userManager.Users.CountAsync(u => u.Created >= date);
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

    #endregion

    #region Impersonation

    public async Task<Result> SignInAsImpersonatedUserAsync(
        int userId,
        int impersonatorId,
        CancellationToken cancellationToken = default
    )
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return Result.Failure(ImpersonationErrors.UserNotFound);

        // Build full ClaimsPrincipal via Identity's factory (includes roles, security stamp, etc.)
        var principal = await claimsPrincipalFactory.CreateAsync(user);

        // Embed impersonator_id claim so ExitImpersonationCommand can restore the SuperAdmin session
        if (principal.Identity is not ClaimsIdentity identity)
            return Result.Failure(ImpersonationErrors.PrincipalCreationFailed);

        identity.AddClaim(new Claim(ClaimsPrincipalExtensions.ImpersonatorIdClaimType, impersonatorId.ToString()));

        // Session cookie (IsPersistent = false) — impersonation ends on browser close
        await signInManager.Context.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false }
        );

        return Result.Success();
    }

    public async Task<Result> SignInWithIdAsync(
        int userId,
        bool isPersistent,
        CancellationToken cancellationToken = default
    )
    {
        // IgnoreQueryFilters(["TenantFilter"]) is intentional here:
        // During an active impersonation session, ApplicationDbContext.CurrentTenantId equals
        // the impersonated tenant's ID. ApplicationUser implements IMayBelongToTenant, so the
        // global TenantFilter (CurrentTenantId == null || e.TenantId == CurrentTenantId) would
        // exclude the SuperAdmin (TenantId = null) from standard queries.
        // userManager.FindByIdAsync() goes through EF Core and is therefore affected.
        // We bypass only the TenantFilter — the SoftDelete filter remains active.
        var user = await userManager
            .Users.IgnoreQueryFilters(["TenantFilter"])
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
            return Result.Failure(ImpersonationErrors.UserNotFound);

        await signInManager.SignInAsync(user, isPersistent);
        return Result.Success();
    }

    public async Task<Result> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        // Step 1: Find the user by email.
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            // Equalize response time with the "user found, wrong password" path to prevent
            // timing-based user enumeration. Without this, a missing account returns in ~1ms
            // (DB lookup only) while a bad password takes ~100ms (PBKDF2 hash work).
            userManager.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), _dummyPasswordHash, password);
            return Result.Failure(UserErrors.InvalidCredentials);
        }

        // Step 2: Validate credentials without signing in yet.
        // CheckPasswordSignInAsync respects lockout; it does NOT set the auth cookie.
        var check = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (check.IsLockedOut)
            return Result.Failure(UserErrors.AccountLockedOut);

        if (!check.Succeeded)
            return Result.Failure(UserErrors.InvalidCredentials);

        // Step 3: Atomically increment SessionVersion and retrieve the exact value written.
        // Uses provider-aware SQL (SQL Server: OUTPUT INSERTED, PostgreSQL: RETURNING) to
        // close the race window where two concurrent logins could both read the same
        // post-increment value and share the same cookie version (sv):
        //   T0: Login A increments → 6.  T1: Login B increments → 7.
        //   Without atomic return: A reloads 7, B reloads 7 → both cookies get sv=7, both survive.
        //   With atomic return:    A gets 6 returned, B gets 7 returned → unique sv per session.
        user.SessionVersion = await dbContext.IncrementSessionVersionAsync(user.Id, cancellationToken);

        // Step 4: Sign in with a persistent 7-day sliding cookie.
        await signInManager.SignInAsync(user, isPersistent: true);
        return Result.Success();
    }

    #endregion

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
