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
                    }
                );
                added++;
                continue;
            }

            // IsActive is deliberately not synced: a shop that retired a coin it does not trade
            // should not have it reappear on every restart.
            if (
                coin.GramWeight == spec.GramWeight
                && coin.Fineness == spec.Fineness
                && coin.DisplayOrder == spec.DisplayOrder
            )
                continue;

            coin.GramWeight = spec.GramWeight;
            coin.Fineness = spec.Fineness;
            coin.DisplayOrder = spec.DisplayOrder;
            updated++;
        }

        // Codes the catalog has replaced. Deactivated rather than deleted — drawer balances and
        // movements point at them — so nothing new can be booked against a coin whose price nobody
        // quotes any more.
        //
        // This is the catalog superseding its own code, not a shop retiring a coin it does not
        // trade; the second is the shop's IsActive and is never overwritten above.
        var superseded = 0;

        foreach (var code in GoldCoinCatalog.Superseded)
        {
            if (existing.TryGetValue(code, out var coin) && coin.IsActive)
            {
                coin.IsActive = false;
                superseded++;
            }
        }

        if (added + updated + superseded > 0)
            await context.SaveChangesAsync();

        LogGoldCoinsSynced(logger, added, updated, superseded);
    }

    [LoggerMessage(
        LogLevel.Information,
        "Seeded gold coins: {Added} added, {Updated} spec-synced, {Superseded} superseded"
    )]
    private static partial void LogGoldCoinsSynced(ILogger logger, int added, int updated, int superseded);
}
