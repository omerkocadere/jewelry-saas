using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Turns loaded drawers into the Kasa cards: every holding in has, and the totals a jeweler reads.
/// </summary>
/// <remarks>
/// <para>One copy shared by the Kasa list and the single-drawer view, because the two must not be able
/// to disagree about what a drawer holds — a jeweler reads them side by side, and the total on the
/// card is the one they trust.</para>
///
/// <para><b>Measured the way a fiş is.</b> Every row goes through <see cref="FineValuation.Of"/> on
/// the request's <see cref="ValuationBoard"/>, so a çeyrek counts here at exactly the has çarpanı it
/// counted for on the fiş that put it in the drawer. A second rule for the drawer would be a second
/// answer to "how much has is this", and the day's işlem kârı would stop reconciling with anything the
/// screen shows.</para>
///
/// <para><b>Silver never becomes gold.</b> A silver bar is has gümüş and totalled on its own; the two
/// metals share no rate on this screen. Cash is has altın at today's rate — the one row whose value
/// moves between two refreshes, and it is marked as such.</para>
///
/// <para>Not redacted for any role: a drawer holds coins, hurda, bars and money, never a piece off the
/// shelf, so none of these figures can be subtracted from anything to reveal a workmanship.</para>
/// </remarks>
internal static class VaultSummaryMapper
{
    public static async Task<IReadOnlyList<VaultSummaryDto>> MapAsync(
        IReadOnlyCollection<Vault> vaults,
        IApplicationDbContext context,
        Valuer valuer,
        CancellationToken cancellationToken
    )
    {
        if (vaults.Count == 0)
            return [];

        var vaultIds = vaults.Select(v => v.Id).ToList();

        var balances = await VaultBalanceRows.RowsAsync(
            context.VaultBalances.Where(b => vaultIds.Contains(b.VaultId)),
            cancellationToken
        );

        // The drawer card's "has anyone touched this today?" — one round trip for every card, and per
        // drawer a correlated MAX, which SQL Server answers as a backward TOP 1 on the movements'
        // (VaultId, OccurredAt, Id) index: a seek per drawer, whatever its age. A GROUP BY over the
        // listed drawers' movements gives the same answer by reading every movement they ever had
        // (measured: 562 logical reads for a 3k and a 60k drawer, against 8 this way).
        //
        // Of any kind: these are the cards the caller already chose, drawers or accounts.
        var lastMovements = await context
            .Vaults.AsNoTracking()
            .OfAnyKind()
            .Where(v => vaultIds.Contains(v.Id))
            .Select(v => new
            {
                VaultId = v.Id,
                LastAt = context.VaultMovements.Where(m => m.VaultId == v.Id).Max(m => (DateTimeOffset?)m.OccurredAt),
            })
            .ToDictionaryAsync(x => x.VaultId, x => x.LastAt, cancellationToken);

        var board = await valuer.BoardAsync(cancellationToken);
        var byVault = balances.ToLookup(b => b.VaultId, b => (b.Asset, b.Quantity));

        return [.. vaults.Select(v => Map(v, byVault[v.Id], board, lastMovements.GetValueOrDefault(v.Id)))];
    }

    /// <summary>One drawer's card, from what it holds and the board it is measured against.</summary>
    /// <param name="held">The drawer's balance rows, zero rows included — they are dropped here.</param>
    public static VaultSummaryDto Map(
        Vault vault,
        IEnumerable<(ValuableRef Asset, decimal Quantity)> held,
        ValuationBoard board,
        DateTimeOffset? lastMovementAt
    )
    {
        // A row that reached zero is kept in the table so the history stays addressable, but "0 çeyrek"
        // on a phone card is a line that costs a line and says nothing. Ordered as the history picker
        // (GetVaultAssetsQuery) and Varlıklarım order a drawer, so every screen lists it the same way.
        var holdings = held.Where(h => h.Quantity != 0m)
            .OrderBy(h => h.Asset.Kind)
            .ThenBy(h => h.Asset.AssetKey, StringComparer.Ordinal)
            .Select(h => Holding(h.Asset, h.Quantity, board))
            .ToList();

        var gold = TotalOf(holdings, FineMetal.Gold);
        var silver = TotalOf(holdings, FineMetal.Silver);

        return new VaultSummaryDto(
            vault.Id,
            vault.Name,
            vault.Code,
            vault.Kind,
            vault.StoreId,
            vault.Store?.Name,
            vault.IsActive,
            vault.IsStoreDefault,
            holdings,
            gold.Total,
            gold.IsComplete,
            silver.Total,
            silver.IsComplete,
            RatesOf(holdings, board),
            lastMovementAt
        );
    }

    private static VaultHoldingDto Holding(ValuableRef asset, decimal quantity, ValuationBoard board)
    {
        var metal = RegisterOf(asset.Kind);
        var isCash = asset.Kind == ValuableKind.Cash;

        return new VaultHoldingDto(
            ValuableRefDto.From(asset),
            quantity,
            FineValuation.Of(asset, quantity, metal, board).Fine,
            metal,
            FloatsWithRate: isCash
        );
    }

    /// <summary>
    /// The register a drawer row is counted in. Money belongs to no metal, and on this screen it is
    /// has altın — the unit the jeweler reads the drawer in.
    /// </summary>
    private static FineMetal RegisterOf(ValuableKind kind) =>
        kind == ValuableKind.SilverBar ? FineMetal.Silver : FineMetal.Gold;

    /// <summary>
    /// One register's total, and whether it is every row of that register.
    /// </summary>
    /// <remarks>
    /// <para>The sum of the valued rows. Each row is already rounded, so the total is exactly the
    /// column above it and a jeweler adding the rows by hand lands on the same figure.</para>
    ///
    /// <para>Completeness is asked of this register's rows alone. A sterling note nothing can value
    /// shortens the drawer's gold and leaves its silver bars exactly right, and a card that marked
    /// both short would be wrong about one of them.</para>
    /// </remarks>
    private static (decimal Total, bool IsComplete) TotalOf(List<VaultHoldingDto> holdings, FineMetal metal)
    {
        var rows = holdings.FindAll(h => h.FineMetal == metal);

        return (rows.Sum(h => h.FineValue ?? 0m), rows.TrueForAll(h => h.FineValue is not null));
    }

    /// <summary>The has altın rate each valued currency in the drawer was divided by.</summary>
    /// <remarks>
    /// Only the currencies whose cash was actually valued: a rate beside a drawer that holds none of
    /// that money explains no figure on its card.
    /// </remarks>
    private static List<PureGoldRateQuoteDto> RatesOf(List<VaultHoldingDto> holdings, ValuationBoard board)
    {
        var valued = holdings
            .Where(h => h is { FloatsWithRate: true, FineValue: not null })
            .Select(h => h.Asset.Currency?.ToDisplayCurrency())
            .OfType<DisplayCurrency>()
            .ToHashSet();

        return
        [
            .. board
                .GoldRates.Where(rate => valued.Contains(rate.Key))
                .OrderBy(rate => rate.Key)
                .Select(rate => new PureGoldRateQuoteDto(
                    rate.Key,
                    rate.Value.Price,
                    rate.Value.AsOf,
                    rate.Value.Source
                )),
        ];
    }
}
