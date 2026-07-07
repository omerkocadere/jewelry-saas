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
        // Studio tiers (12-month validity). Editable after seeding. Launch pricing (option B, user decision
        // 2026-07-06): ~$0.20-0.25/credit — 2-3× Pebblely's per-image band, carried by the jewelry-specialist
        // positioning; the launch "+50% credits" campaign is a SuperAdmin edit, never a price cut.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 100, ValidityDays: 365, Price: 25m),
            (Name: "Studio Plus", Credits: 300, ValidityDays: 365, Price: 69m),
            (Name: "Studio Pro", Credits: 800, ValidityDays: 365, Price: 159m),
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
