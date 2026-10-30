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
        // Studio tiers, 12-month validity, priced per credit at $0.20 / $0.15 / $0.12 (user decision).
        // Every image is 1 credit — a 2K master on every channel — so per-credit IS per-image.
        //
        // COGS is $0.06 a credit and that number is MEASURED, not quoted from a price list: production runs
        // `Provider: KieAi`, kie bills 1000 of its own credits for $5, and a 2K nano-banana-2 render costs 12
        // of them. `AiStudioJob.VendorCredits` records the vendor's side of every job — 57 reporting jobs
        // averaged 11.3 kie-credits per credit charged, so $0.0565 actual. Storage and the planner LLM bill
        // nothing yet; at volume they will, which is the room these margins have to leave.
        //
        // Do NOT price from the playbook's $0.12: that is fal.ai's 2K rate, and fal is not the live provider.
        // Reading it as our cost made an earlier revision of this comment defend $0.20 as a "3x margin" when
        // it was really 3.3x of a different vendor's price.
        //
        // Deliberately aggressive, because the product is new and nobody knows it works: the entry ticket
        // matters more than the unit price to someone who has never seen a render. $20 is a decision a tenant
        // owner makes without a meeting. Gross margin lands at 70% / 60% / 50%.
        //
        // The curve stays KINKED, not linear — the middle drops the unit price 25% off entry, the top a
        // further 15 points to 40%, so Studio Plus is the obvious buy. The UI badge is derived from that
        // largest drop rather than hardcoded (see `credit-packages.ts`), so repricing moves it automatically.
        //
        // EVERY STEP HAS TO BE WORTH TAKING. The top tier was briefly $130, for resilience against a kie
        // price rise, and that broke the ladder: $45 to $130 is nearly triple the money for 13% off the unit
        // price — a step nobody climbs. $120 makes it 20%, in line with the 25% below it. A vendor rise is
        // hypothetical and repricing answers it in an afternoon (these rows are data, not code); a tier with
        // no reason to exist is a present-tense defect, so the present-tense problem wins.
        //
        // Blended margin should be planned at ~55-60%, not 70: the tier people actually pick is not the
        // entry one, and the deepest tier is both the thinnest margin and the one heavy users buy.
        //
        // Floor is roughly $0.10: below it a single vendor price rise, or storage and planner costs arriving
        // at volume, puts growth underwater — and then the price has to go up under pressure instead of by
        // choice. There is no need to go near it; kie is cheap enough that generosity is affordable here.
        //
        // Insert-only (see the type doc), so this repricing decides NEW installs only — a live catalog is
        // repriced as data, by editing its rows.
        var defaults = new[]
        {
            (Name: "Studio Starter", Credits: 100, ValidityDays: 365, Price: 20m),
            (Name: "Studio Plus", Credits: 300, ValidityDays: 365, Price: 45m),
            (Name: "Studio Pro", Credits: 1000, ValidityDays: 365, Price: 120m),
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
