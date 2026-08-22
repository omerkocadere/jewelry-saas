using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Turns loaded drawers into the summaries every drawer screen shows.
/// </summary>
/// <remarks>
/// One copy shared by the "my drawers" list and the single-drawer view, because the two must not be
/// able to disagree about what a drawer holds — a jeweler reads them side by side, and the total on
/// the card is the one they trust.
/// </remarks>
internal static class VaultSummaryMapper
{
    public static async Task<IReadOnlyList<VaultSummaryDto>> MapAsync(
        IReadOnlyCollection<Vault> vaults,
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        if (vaults.Count == 0)
            return [];

        // The whole catalog rather than only the ids in hand: it is a handful of global rows, and
        // filtering it per drawer would be a query per screen for nothing.
        var coins = await context.GoldCoins.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);

        var vaultIds = vaults.Select(v => v.Id).ToList();

        // One grouped query rather than a "latest movement" join per drawer. The drawer card shows it
        // to answer "has anyone touched this today?", which is worth exactly one round trip.
        var lastMovements = await context
            .VaultMovements.AsNoTracking()
            .Where(m => vaultIds.Contains(m.VaultId))
            .GroupBy(m => m.VaultId)
            .Select(g => new { VaultId = g.Key, LastAt = g.Max(m => m.OccurredAt) })
            .ToDictionaryAsync(x => x.VaultId, x => x.LastAt, cancellationToken);

        return [.. vaults.Select(v => Map(v, coins, lastMovements.GetValueOrDefault(v.Id)))];
    }

    private static VaultSummaryDto Map(
        Vault vault,
        IReadOnlyDictionary<int, GoldCoin> coins,
        DateTimeOffset? lastMovementAt
    )
    {
        // A row that reached zero is dropped rather than shown: an emptied drawer keeps its row so the
        // history stays addressable, but "0 çeyrek" on a phone card is a line that costs a line and
        // says nothing.
        var held = vault.Balances.Where(b => b.Quantity != 0).ToList();
        var holdings = VaultHoldings.Of(held, coins);

        var rows = held
            .Where(b => b.Kind != ValuableKind.Cash)
            .Select(b =>
            {
                var fine = VaultHoldings.Of([b], coins);

                return new VaultBalanceDto(
                    ValuableRefDto.From(b.Asset),
                    b.Quantity,
                    fine.PureGoldGrams,
                    fine.PureSilverGrams
                );
            })
            .OrderBy(b => b.Asset.Kind)
            .ThenBy(b => b.Asset.AssetKey)
            .ToList();

        var cash = holdings
            .Cash.Select(kv => new CashBalanceDto(kv.Key, kv.Value))
            .OrderBy(c => c.Currency)
            .ToList();

        return new VaultSummaryDto(
            vault.Id,
            vault.Name,
            vault.Code,
            vault.StoreId,
            vault.Store?.Name ?? string.Empty,
            vault.IsActive,
            rows,
            cash,
            holdings.PureGoldGrams,
            holdings.PureSilverGrams,
            lastMovementAt
        );
    }
}
