using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Configuration options for SuperAdmin seeding.
/// </summary>
public class SuperAdminOptions
{
    public const string SectionName = "SuperAdmin";

    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FirstName { get; set; } = "Super";
    public string LastName { get; set; } = "Admin";
}

/// <summary>
/// Seeds the SuperAdmin user from configuration.
/// SuperAdmin has TenantId = null and can access all tenant data.
/// </summary>
public static partial class SuperAdminSeeder
{
    public static async Task SeedAsync(
        UserManager<ApplicationUser> userManager,
        IOptions<SuperAdminOptions> options,
        ILogger logger
    )
    {
        var config = options.Value;

        if (string.IsNullOrWhiteSpace(config.Email) || string.IsNullOrWhiteSpace(config.Password))
        {
            LogSuperAdminConfigNotFound(logger);
            return;
        }

        LogSeedingSuperAdmin(logger);

        var existingUser = await userManager.FindByEmailAsync(config.Email);
        if (existingUser is not null)
        {
            // Ensure user has SuperAdmin role
            if (!await userManager.IsInRoleAsync(existingUser, Roles.SuperAdmin))
            {
                var addRoleResult = await userManager.AddToRoleAsync(existingUser, Roles.SuperAdmin);
                if (addRoleResult.Succeeded)
                {
                    LogAddedSuperAdminRole(logger, config.Email);
                }
                else
                {
                    LogAddSuperAdminRoleFailed(
                        logger,
                        config.Email,
                        string.Join(", ", addRoleResult.Errors.Select(e => e.Description))
                    );
                }
            }
            else
            {
                LogSuperAdminAlreadyExists(logger, config.Email);
            }
            return;
        }

        // The one password the app sets from configuration is held to the rule every other one is: past the login's
        // ceiling the account could never sign in, and under the floor Identity would refuse it with only a log line.
        // Startup stops instead, naming the setting and never the password.
        if (config.Password.Length is < PasswordRules.MinLength or > PasswordRules.MaxLength)
            throw new InvalidOperationException(
                $"SuperAdmin:Password must be {PasswordRules.MinLength} to {PasswordRules.MaxLength} characters long "
                    + $"(PasswordRules, the rule every password the app sets is held to); the configured one is "
                    + $"{config.Password.Length}."
            );

        // Create new SuperAdmin user
        var superAdmin = new ApplicationUser
        {
            UserName = config.Email,
            Email = config.Email,
            EmailConfirmed = true, // SuperAdmin email is pre-verified
            FirstName = config.FirstName,
            LastName = config.LastName,
            TenantId = null, // SuperAdmin has no tenant - can access all
        };

        var createResult = await userManager.CreateAsync(superAdmin, config.Password);
        if (!createResult.Succeeded)
        {
            LogCreateSuperAdminFailed(logger, string.Join(", ", createResult.Errors.Select(e => e.Description)));
            return;
        }

        // Add to SuperAdmin role
        var roleResult = await userManager.AddToRoleAsync(superAdmin, Roles.SuperAdmin);
        if (roleResult.Succeeded)
        {
            LogSuperAdminCreated(logger, config.Email);
        }
        else
        {
            LogAddSuperAdminRoleToNewUserFailed(
                logger,
                string.Join(", ", roleResult.Errors.Select(e => e.Description))
            );
        }
    }

    [LoggerMessage(
        LogLevel.Warning,
        "SuperAdmin configuration not found. Set SuperAdmin:Email and SuperAdmin:Password in configuration or user-secrets."
    )]
    private static partial void LogSuperAdminConfigNotFound(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Seeding SuperAdmin user...")]
    private static partial void LogSeedingSuperAdmin(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Added SuperAdmin role to existing user: {Email}")]
    private static partial void LogAddedSuperAdminRole(ILogger logger, string email);

    [LoggerMessage(LogLevel.Error, "Failed to add SuperAdmin role to {Email}: {Errors}")]
    private static partial void LogAddSuperAdminRoleFailed(ILogger logger, string email, string errors);

    [LoggerMessage(LogLevel.Debug, "SuperAdmin user already exists: {Email}")]
    private static partial void LogSuperAdminAlreadyExists(ILogger logger, string email);

    [LoggerMessage(LogLevel.Error, "Failed to create SuperAdmin user: {Errors}")]
    private static partial void LogCreateSuperAdminFailed(ILogger logger, string errors);

    [LoggerMessage(LogLevel.Information, "Created SuperAdmin user: {Email}")]
    private static partial void LogSuperAdminCreated(ILogger logger, string email);

    [LoggerMessage(LogLevel.Error, "Failed to add SuperAdmin role: {Errors}")]
    private static partial void LogAddSuperAdminRoleToNewUserFailed(ILogger logger, string errors);
}
