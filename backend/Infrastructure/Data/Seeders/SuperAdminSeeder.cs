using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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
public static class SuperAdminSeeder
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
            logger.LogWarning(
                "SuperAdmin configuration not found. Set SuperAdmin:Email and SuperAdmin:Password in configuration or user-secrets."
            );
            return;
        }

        logger.LogInformation("Seeding SuperAdmin user...");

        var existingUser = await userManager.FindByEmailAsync(config.Email);
        if (existingUser is not null)
        {
            // Ensure user has SuperAdmin role
            if (!await userManager.IsInRoleAsync(existingUser, Roles.SuperAdmin))
            {
                var addRoleResult = await userManager.AddToRoleAsync(existingUser, Roles.SuperAdmin);
                if (addRoleResult.Succeeded)
                {
                    logger.LogInformation("Added SuperAdmin role to existing user: {Email}", config.Email);
                }
                else
                {
                    logger.LogError(
                        "Failed to add SuperAdmin role to {Email}: {Errors}",
                        config.Email,
                        string.Join(", ", addRoleResult.Errors.Select(e => e.Description))
                    );
                }
            }
            else
            {
                logger.LogDebug("SuperAdmin user already exists: {Email}", config.Email);
            }
            return;
        }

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
            logger.LogError(
                "Failed to create SuperAdmin user: {Errors}",
                string.Join(", ", createResult.Errors.Select(e => e.Description))
            );
            return;
        }

        // Add to SuperAdmin role
        var roleResult = await userManager.AddToRoleAsync(superAdmin, Roles.SuperAdmin);
        if (roleResult.Succeeded)
        {
            logger.LogInformation("Created SuperAdmin user: {Email}", config.Email);
        }
        else
        {
            logger.LogError(
                "Failed to add SuperAdmin role: {Errors}",
                string.Join(", ", roleResult.Errors.Select(e => e.Description))
            );
        }
    }
}
