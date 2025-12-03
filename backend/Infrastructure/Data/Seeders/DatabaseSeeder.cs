using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Orchestrates all database seeders.
/// Called from Program.cs on application startup.
/// </summary>
public static class DatabaseSeeder
{
    /// <summary>
    /// Runs all seeders in the correct order.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var services = scope.ServiceProvider;

        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger("DatabaseSeeder");

        try
        {
            // 0. Apply pending migrations
            var context = services.GetRequiredService<ApplicationDbContext>();
            logger.LogInformation("Applying database migrations...");
            await context.Database.MigrateAsync();

            logger.LogInformation("Starting database seeding...");

            // 1. Seed roles first (required for SuperAdmin)
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
            await RoleSeeder.SeedAsync(roleManager, logger);

            // 2. Seed SuperAdmin user
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var superAdminOptions = services.GetRequiredService<IOptions<SuperAdminOptions>>();
            await SuperAdminSeeder.SeedAsync(userManager, superAdminOptions, logger);

            logger.LogInformation("Database seeding completed successfully");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while seeding the database");
            throw new InvalidOperationException("Database seeding failed. See inner exception for details.", ex);
        }
    }
}
