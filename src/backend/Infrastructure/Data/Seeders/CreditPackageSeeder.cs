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
        // Studio tiers (12-month validity). Editable after seeding.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 60, ValidityDays: 365, Price: 45m),
            (Name: "Studio Plus", Credits: 180, ValidityDays: 365, Price: 120m),
            (Name: "Studio Pro", Credits: 450, ValidityDays: 365, Price: 270m),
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
