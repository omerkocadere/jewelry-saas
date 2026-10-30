using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Orchestrates database migrations and seeders.
/// Called from Program.cs on application startup.
/// </summary>
public static partial class DatabaseSeeder
{
    /// <summary>
    /// Applies pending migrations (Development only) and runs all seeders in the correct order.
    /// WARNING: Auto-migration is disabled in Production. Use CI/CD pipeline or manual migration instead.
    /// </summary>
    /// <remarks>Runs in the platform scope: roles, the SuperAdmin and the catalogs belong to no tenant.</remarks>
    public static Task SeedAsync(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<IDataScopeRunner>().InPlatformAsync(SeedInScopeAsync);

    private static async Task SeedInScopeAsync(IServiceProvider services)
    {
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
                var pendingMigrations = (await context.Database.GetPendingMigrationsAsync()).ToList();
                if (pendingMigrations.Count > 0)
                {
                    LogApplyingMigrations(logger, pendingMigrations.Count);
                    await context.Database.MigrateAsync();
                }
            }
            else
            {
                // In Production, just verify database is accessible
                LogSkippingMigrations(logger);
                await context.Database.CanConnectAsync();
            }

            LogStartingSeeding(logger);

            // 1. Seed roles first (required for SuperAdmin)
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
            await RoleSeeder.SeedAsync(roleManager, logger);

            // 2. Seed SuperAdmin user
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var superAdminOptions = services.GetRequiredService<IOptions<SuperAdminOptions>>();
            await SuperAdminSeeder.SeedAsync(userManager, superAdminOptions, logger);

            // 3. Seed categories (global data)
            await CategorySeeder.SeedAsync(context, logger);

            // 4. Seed subscription plans (must run before any tenant registration creates a trial)
            await SubscriptionPlanSeeder.SeedAsync(context, logger);

            // 5. Seed AI Studio credit packages (catalog; editable by SuperAdmin afterwards)
            await CreditPackageSeeder.SeedAsync(context, logger);

            // 6. Seed the AI Studio creative direction catalog (editable by SuperAdmin afterwards)
            await CreativeDirectionSeeder.SeedAsync(context, logger);

            // 7. Sync the sarrafiye catalog (global data; mint specifications owned by GoldCoinCatalog).
            // Takes the cache because every reader goes through GoldCoinCatalogReader's cached snapshot —
            // a corrected weight that is not invalidated stays invisible until the TTL turns over.
            var cache = services.GetRequiredService<ICacheService>();
            await GoldCoinSeeder.SeedAsync(context, cache, logger);

            LogSeedingCompleted(logger);
        }
        catch (Exception ex)
        {
            LogSeedingFailed(logger, ex);
            throw new InvalidOperationException("Database seeding failed. See inner exception for details.", ex);
        }
    }

    [LoggerMessage(LogLevel.Information, "Development environment detected. Applying {Count} pending migration(s)...")]
    private static partial void LogApplyingMigrations(ILogger logger, int count);

    [LoggerMessage(
        LogLevel.Information,
        "Production environment. Skipping auto-migration. Verifying database connection..."
    )]
    private static partial void LogSkippingMigrations(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Starting database seeding...")]
    private static partial void LogStartingSeeding(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Database seeding completed successfully")]
    private static partial void LogSeedingCompleted(ILogger logger);

    [LoggerMessage(LogLevel.Error, "An error occurred while seeding the database")]
    private static partial void LogSeedingFailed(ILogger logger, Exception exception);
}
