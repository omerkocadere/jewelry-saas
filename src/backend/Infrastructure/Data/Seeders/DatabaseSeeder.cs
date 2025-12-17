using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Orchestrates database migrations and seeders.
/// Called from Program.cs on application startup.
/// </summary>
public static class DatabaseSeeder
{
    /// <summary>
    /// Applies pending migrations (Development only) and runs all seeders in the correct order.
    /// WARNING: Auto-migration is disabled in Production. Use CI/CD pipeline or manual migration instead.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var services = scope.ServiceProvider;

        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger("DatabaseSeeder");
        var environment = services.GetRequiredService<IHostEnvironment>();

        try
        {
            var context = services.GetRequiredService<ApplicationDbContext>();

            // Apply migrations only in Development
            // Production migrations should be applied via CI/CD pipeline or manually
            if (environment.IsDevelopment())
            {
                logger.LogInformation("Development environment detected. Applying pending migrations...");
                await context.Database.MigrateAsync();
            }
            else
            {
                // In Production, just verify database is accessible
                logger.LogInformation(
                    "Production environment. Skipping auto-migration. Verifying database connection..."
                );
                await context.Database.CanConnectAsync();
            }

            logger.LogInformation("Starting database seeding...");

            // 1. Seed roles first (required for SuperAdmin)
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
            await RoleSeeder.SeedAsync(roleManager, logger);

            // 2. Seed SuperAdmin user
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var superAdminOptions = services.GetRequiredService<IOptions<SuperAdminOptions>>();
            await SuperAdminSeeder.SeedAsync(userManager, superAdminOptions, logger);

            // 3. Seed categories (global data)
            await CategorySeeder.SeedAsync(context, logger);

            logger.LogInformation("Database seeding completed successfully");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while seeding the database");
            throw new InvalidOperationException("Database seeding failed. See inner exception for details.", ex);
        }
    }
}
