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
        // Studio tiers, 12-month validity, priced per credit at $0.35 / $0.25 / $0.20 (user decision).
        // Every image is 1 credit — a 2K master on every channel — so per-credit IS per-image, which is the
        // number a jeweler compares against the market: the per-image ceiling across comparable tools sits
        // near $0.33, and the entry tier is where trust is won or lost, so it holds at $35.
        //
        // The curve is deliberately KINKED, not linear. It used to step $0.35 / $0.30 / $0.25 — a straight
        // line, where no tier stands out and the buyer picks by wallet rather than by value. Now the middle
        // costs $40 more than entry and drops the unit price 29%, while the top costs $125 more for a further
        // 20%: Studio is the obvious buy, which is the tier a shop should land on. Against a vendor cost of
        // roughly $0.065 a credit, even $0.20 keeps a ~3x margin.
        //
        // Insert-only (see the type doc), so this repricing decides NEW installs only — a live catalog is
        // repriced as data, by editing its rows.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 100, ValidityDays: 365, Price: 35m),
            (Name: "Studio Plus", Credits: 300, ValidityDays: 365, Price: 75m),
            (Name: "Studio Pro", Credits: 1000, ValidityDays: 365, Price: 200m),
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
