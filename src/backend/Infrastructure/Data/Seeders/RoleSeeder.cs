using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the required application roles.
/// </summary>
public static partial class RoleSeeder
{
    public static async Task SeedAsync(RoleManager<IdentityRole<int>> roleManager, ILogger logger)
    {
        LogSeedingRoles(logger);

        foreach (var role in Roles.AllRoles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole<int>(role));
                if (result.Succeeded)
                {
                    LogRoleCreated(logger, role);
                }
                else
                {
                    LogCreateRoleFailed(logger, role, string.Join(", ", result.Errors.Select(e => e.Description)));
                }
            }
            else
            {
                LogRoleAlreadyExists(logger, role);
            }
        }

        LogRoleSeedingCompleted(logger);
    }

    [LoggerMessage(LogLevel.Information, "Seeding roles...")]
    private static partial void LogSeedingRoles(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Created role: {Role}")]
    private static partial void LogRoleCreated(ILogger logger, string role);

    [LoggerMessage(LogLevel.Error, "Failed to create role {Role}: {Errors}")]
    private static partial void LogCreateRoleFailed(ILogger logger, string role, string errors);

    [LoggerMessage(LogLevel.Debug, "Role already exists: {Role}")]
    private static partial void LogRoleAlreadyExists(ILogger logger, string role);

    [LoggerMessage(LogLevel.Information, "Role seeding completed")]
    private static partial void LogRoleSeedingCompleted(ILogger logger);
}
