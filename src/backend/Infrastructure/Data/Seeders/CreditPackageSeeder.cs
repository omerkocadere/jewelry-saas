using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the default AI Studio credit packages. Idempotent — only inserts packages not already present
/// (matched by Name). SuperAdmin can rename, reprice, deactivate, or add packages from the admin UI.
/// </summary>
public static partial class CreditPackageSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        // Studio tiers (12-month validity). Editable after seeding. Pricing (spec §13, user decision
        // 2026-07-24). A standard image costs 1 credit, a premium (2K) image 1.5 credits. The launch
        // "+50% credits" campaign is a SuperAdmin edit, never a price cut.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 50, ValidityDays: 365, Price: 25m),
            (Name: "Studio Plus", Credits: 200, ValidityDays: 365, Price: 80m),
            (Name: "Studio Pro", Credits: 500, ValidityDays: 365, Price: 175m),
        };

        var existingSet = (await context.CreditPackages.Select(p => p.Name).ToListAsync()).ToHashSet(
            StringComparer.Ordinal
        );

        var added = 0;
        foreach (var (name, credits, validityDays, price) in defaults)
        {
            if (existingSet.Contains(name))
                continue;

            context.CreditPackages.Add(CreditPackage.Create(name, credits, validityDays, price));
            added++;
        }

        if (added > 0)
        {
            await context.SaveChangesAsync();
            LogPackagesSeeded(logger, added);
        }
        else
        {
            LogPackagesAlreadyExist(logger);
        }
    }

    [LoggerMessage(LogLevel.Information, "Seeded {Count} AI Studio credit package(s)")]
    private static partial void LogPackagesSeeded(ILogger logger, int count);

    [LoggerMessage(LogLevel.Information, "AI Studio credit packages already seeded; skipping")]
    private static partial void LogPackagesAlreadyExist(ILogger logger);
}
