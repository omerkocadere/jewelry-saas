using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds default subscription plans. Idempotent — only inserts plans that do not already exist (matched by Name).
/// SuperAdmin can edit, deactivate, or add additional plans through the admin UI after seeding.
/// </summary>
public static partial class SubscriptionPlanSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        // Catalog: minimal default. SuperAdmin manages the rest from the UI.
        var defaults = new[]
        {
            (Name: "Basic", Modules: TenantModules.Core, PricePerSeat: 50m, ProductLimit: (int?)null),
        };

        var existingNames = await context.SubscriptionPlans.Select(p => p.Name).ToListAsync();
        var existingSet = existingNames.ToHashSet(StringComparer.Ordinal);

        var added = 0;
        foreach (var (name, modules, pricePerSeat, productLimit) in defaults)
        {
            if (existingSet.Contains(name))
                continue;

            var plan = SubscriptionPlan.Create(name, modules, pricePerSeat, productLimit);
            context.SubscriptionPlans.Add(plan);
            added++;
        }

        if (added > 0)
        {
            await context.SaveChangesAsync();
            LogPlansSeeded(logger, added);
        }
        else
        {
            LogPlansAlreadyExist(logger);
        }
    }

    [LoggerMessage(LogLevel.Information, "Seeded {Count} subscription plan(s)")]
    private static partial void LogPlansSeeded(ILogger logger, int count);

    [LoggerMessage(LogLevel.Information, "Subscription plans already seeded; skipping")]
    private static partial void LogPlansAlreadyExist(ILogger logger);
}
