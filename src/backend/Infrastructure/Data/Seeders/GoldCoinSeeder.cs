using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Syncs the <see cref="GoldCoin"/> table to <see cref="GoldCoinCatalog"/>.
/// </summary>
/// <remarks>
/// <para><b>Syncs rather than seeds-once.</b> Coin weights are mint specifications owned by the
/// catalog in code, so a corrected weight has to reach databases that already have the row — a
/// seed-if-empty check would leave every existing shop mispricing coins forever. Matched on
/// <see cref="GoldCoin.Code"/>, which is why that code must never change once shipped.</para>
///
/// <para>Rows the catalog no longer lists are left alone: a retired coin still has movements and
/// tenders pointing at it. Retiring one is a matter of <see cref="GoldCoin.IsActive"/>, not
/// deletion.</para>
/// </remarks>
public static partial class GoldCoinSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        var existing = await context.GoldCoins.ToDictionaryAsync(c => c.Code);

        var added = 0;
        var updated = 0;

        foreach (var spec in GoldCoinCatalog.All)
        {
            if (!existing.TryGetValue(spec.Code, out var coin))
            {
                context.GoldCoins.Add(
                    new GoldCoin
                    {
                        Code = spec.Code,
                        GramWeight = spec.GramWeight,
                        Fineness = spec.Fineness,
                        DisplayOrder = spec.DisplayOrder,
                        IsActive = spec.IsActive,
                        RateSymbol = spec.RateSymbol,
                    }
                );
                added++;
                continue;
            }

            // IsActive is deliberately not synced: a shop that retired a coin it does not trade
            // should not have it reappear on every restart.
            //
            // RateSymbol *is* synced, and has to be: it says which instrument a provider quotes this
            // coin under. When that changes — a provider starts carrying reşat, or renames a symbol —
            // every existing database has to learn it, or those shops keep typing prices by hand with
            // nothing on screen saying why.
            if (
                coin.GramWeight == spec.GramWeight
                && coin.Fineness == spec.Fineness
                && coin.DisplayOrder == spec.DisplayOrder
                && coin.RateSymbol == spec.RateSymbol
            )
                continue;

            coin.GramWeight = spec.GramWeight;
            coin.Fineness = spec.Fineness;
            coin.DisplayOrder = spec.DisplayOrder;
            coin.RateSymbol = spec.RateSymbol;
            updated++;
        }

        if (added + updated > 0)
            await context.SaveChangesAsync();

        LogGoldCoinsSynced(logger, added, updated);
    }

    [LoggerMessage(LogLevel.Information, "Seeded gold coins: {Added} added, {Updated} spec-synced")]
    private static partial void LogGoldCoinsSynced(ILogger logger, int added, int updated);
}
