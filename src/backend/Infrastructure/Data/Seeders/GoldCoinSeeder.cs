using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Syncs the <see cref="GoldCoin"/> table to <see cref="GoldCoinCatalog"/>.
/// </summary>
/// <remarks>
/// <para><b>Syncs rather than seeds-once.</b> Coin weights are mint specifications owned by the
/// catalog in code, so a corrected weight has to reach databases that already have the row — a
/// seed-if-empty check would leave every existing tenant mispricing coins forever. Matched on
/// <see cref="GoldCoin.Code"/>, which is why that code must never change once shipped.</para>
///
/// <para>Rows the catalog no longer lists are left alone: a retired coin still has movements and
/// tenders pointing at it. Retiring one is a matter of <see cref="GoldCoin.IsActive"/>, not
/// deletion.</para>
/// </remarks>
public static partial class GoldCoinSeeder
{
    /// <param name="cache">
    /// Invalidated whenever a row actually changes — see the remarks on why that is not optional.
    /// </param>
    /// <remarks>
    /// <para><b>Writing the row is only half of applying a spec.</b> Nothing reads
    /// <c>GoldCoins</c> directly: every caller goes through <c>GoldCoinCatalogReader</c>, which
    /// holds the whole catalog in a <c>HybridCache</c> entry under
    /// <see cref="CacheTags.GoldCoins"/>. Saving without dropping that tag leaves the corrected
    /// weight in the table and the old one in front of it until the TTL turns over — pricing coins
    /// and booking fine gold off a figure this method has just decided is wrong.</para>
    ///
    /// <para>It is worst on the deploy that makes it likeliest. On a rolling restart the instance
    /// still serving requests holds the stale catalog in a distributed cache the booting instance
    /// writes past, so both keep using it — which is precisely the case "sync rather than
    /// seed-once" exists to fix.</para>
    /// </remarks>
    public static async Task SeedAsync(ApplicationDbContext context, ICacheService cache, ILogger logger)
    {
        var existing = await context.GoldCoins.ToDictionaryAsync(c => c.Code);

        var added = 0;
        var updated = 0;

        foreach (var spec in GoldCoinCatalog.All)
        {
            // A fresh entity, never the catalog's own instance: GoldCoinCatalog.All is a static list
            // of shared objects, and handing one to the change tracker would let EF stamp a generated
            // key onto the catalog itself — which the next seed in the same process would then read
            // back as an already-persisted row.
            if (!existing.TryGetValue(spec.Code, out var coin))
            {
                var created = new GoldCoin { Code = spec.Code, IsActive = spec.IsActive };
                created.ApplySpec(spec);

                context.GoldCoins.Add(created);
                added++;
                continue;
            }

            if (coin.MatchesSpec(spec))
                continue;

            coin.ApplySpec(spec);
            updated++;
        }

        if (added + updated > 0)
        {
            await context.SaveChangesAsync();
            await cache.RemoveByTagAsync(CacheTags.GoldCoins);
        }

        LogGoldCoinsSynced(logger, added, updated);
    }

    [LoggerMessage(LogLevel.Information, "Seeded gold coins: {Added} added, {Updated} spec-synced")]
    private static partial void LogGoldCoinsSynced(ILogger logger, int added, int updated);
}
