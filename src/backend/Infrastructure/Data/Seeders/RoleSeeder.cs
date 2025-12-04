using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the required application roles.
/// </summary>
public static class RoleSeeder
{
    public static async Task SeedAsync(RoleManager<IdentityRole<int>> roleManager, ILogger logger)
    {
        logger.LogInformation("Seeding roles...");

        foreach (var role in Roles.AllRoles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole<int>(role));
                if (result.Succeeded)
                {
                    logger.LogInformation("Created role: {Role}", role);
                }
                else
                {
                    logger.LogError(
                        "Failed to create role {Role}: {Errors}",
                        role,
                        string.Join(", ", result.Errors.Select(e => e.Description))
                    );
                }
            }
            else
            {
                logger.LogDebug("Role already exists: {Role}", role);
            }
        }

        logger.LogInformation("Role seeding completed");
    }
}
