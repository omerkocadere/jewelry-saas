using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the default AI Studio credit packages. Insert-only and idempotent, matched by Name: an existing row
/// is never touched, so repricing a live catalog is a data change, not a code change. (There is no package
/// admin UI yet — <see cref="CreditPackage.Update"/> and the activate/deactivate methods exist on the entity
/// but nothing calls them. Until that surface is built, editing this table means editing the rows directly.)
/// </summary>
public static partial class CreditPackageSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        // Studio tiers, 12-month validity, priced per credit at $0.35 / $0.30 / $0.25 (user decision,
        // 2026-08-17). Every image is 1 credit — a 2K master on every channel — so per-credit IS per-image,
        // which is the number a jeweler compares against the market: the per-image ceiling across comparable
        // tools sits near $0.33, and the entry tier is where trust is won or lost. Against a vendor cost of
        // roughly $0.065 a credit, even the deepest tier keeps a wide margin.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 100, ValidityDays: 365, Price: 35m),
            (Name: "Studio Plus", Credits: 300, ValidityDays: 365, Price: 90m),
            (Name: "Studio Pro", Credits: 1000, ValidityDays: 365, Price: 250m),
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
