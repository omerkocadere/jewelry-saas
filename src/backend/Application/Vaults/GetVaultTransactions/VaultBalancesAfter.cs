using System.Text.Json;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultTransactions;

/// <summary>A movement's place in a drawer's ledger: when it happened, then the order it was written in.</summary>
internal readonly record struct MovementKey(DateTimeOffset OccurredAt, int Id) : IComparable<MovementKey>
{
    public int CompareTo(MovementKey other)
    {
        var byTime = OccurredAt.CompareTo(other.OccurredAt);

        return byTime != 0 ? byTime : Id.CompareTo(other.Id);
    }

    public static bool operator <(MovementKey left, MovementKey right) => left.CompareTo(right) < 0;

    public static bool operator <=(MovementKey left, MovementKey right) => left.CompareTo(right) <= 0;

    public static bool operator >(MovementKey left, MovementKey right) => left.CompareTo(right) > 0;

    public static bool operator >=(MovementKey left, MovementKey right) => left.CompareTo(right) >= 0;
}

/// <summary>One valuable in one drawer — what a balance is a balance of.</summary>
internal readonly record struct DrawerAsset(int VaultId, ValuableRef Asset);

/// <summary>What the drawer held of a movement's valuable right after that movement — a row of <see cref="VaultBalancesAfter.Read"/>.</summary>
/// <remarks>Query-only: materialised by <c>Database.SqlQuery</c>, never persisted, never on the wire.</remarks>
internal sealed class BalanceAfterRow
{
    public int MovementId { get; init; }

    // An ad-hoc SqlQuery type takes neither the model's configurations nor its decimal convention, so the
    // provider warns at the first read unless the type says its store type: the columns' own, a balance less
    // and plus movements of it (VaultBalances.Quantity, VaultMovements.Quantity).
    [Precision(18, 2)]
    public decimal Quantity { get; init; }
}

/// <summary>
/// What a drawer held of a valuable right after a transaction moved it — the history's "bakiye".
/// </summary>
/// <remarks>
/// <para><b>Counted back from the balance the drawer holds now, never forward from the start.</b>
/// <c>VaultBalance</c> already says what is in the drawer, so what it held after any movement is that
/// minus everything written after it. A page deep in the history therefore reads only the movements of
/// the valuables it shows, from its oldest line to now, and never the drawer's whole past.</para>
///
/// <para><b>Per drawer, so a page of several drawers keeps each one's own.</b> A balance is what <i>a</i>
/// drawer holds, never the tenant's: the page's movements are grouped by the (drawer, valuable) they moved
/// and each group is counted back from its own drawer's balance. A transfer is two blocks, one in each
/// drawer, and reads the debit in one and the credit in the other.</para>
///
/// <para><b>In the order of the date, not of writing.</b> A hand-typed entry may be dated in the past,
/// and the list is ordered by that date, so the balance is too: an entry typed today for last week is
/// counted where it sits in the list, and the lines after it show the balance with it in. That is why
/// the balance is not stored on the movement at write time, where it would answer a different question.</para>
///
/// <para><b>A movement block is read line by line, a fiş per valuable.</b> A transfer, a cari entry or a
/// hand-typed row has a leg for each of its movements, so each leg carries the balance after its own
/// movement — and a cancelled one reads as the debit and then the return, the drawer going down and
/// back up. A fiş is read from its document, whose legs have no movement to be matched to, so it
/// carries one balance per valuable: right after the fiş's own movements, the ones stamped with its
/// own time. A cancellation writes later ones into the same transaction, and the fiş reads before its
/// undoing.</para>
/// </remarks>
internal static class VaultBalancesAfter
{
    /// <summary>The balances of a page: per movement for a movement block, per valuable for a fiş.</summary>
    /// <param name="pageMovements">
    /// Every movement of the page's transactions, each in its own drawer — the rows the handler has already
    /// read to draw the blocks. Their ids are all the balance read is handed.
    /// </param>
    public static async Task<IReadOnlyDictionary<int, IReadOnlyList<VaultBalanceAfterDto>>> ForPageAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TransactionHead> heads,
        IReadOnlyCollection<VaultMovement> pageMovements,
        CancellationToken cancellationToken
    )
    {
        if (pageMovements.Count == 0)
            return new Dictionary<int, IReadOnlyList<VaultBalanceAfterDto>>();

        var after = await Read(context, [.. pageMovements.Select(m => m.Id)])
            .ToDictionaryAsync(r => r.MovementId, r => r.Quantity, cancellationToken);

        var byId = heads.ToDictionary(h => h.Id);

        // A movement always opens its drawer row, so a line with no balance is a broken ledger; it
        // reads no figure rather than a wrong one.
        return pageMovements
            .Where(m => after.ContainsKey(m.Id))
            .Select(m => new ShownMovement(
                m.VaultTransactionId,
                m.Id,
                new DrawerAsset(m.VaultId, m.Asset),
                new MovementKey(m.OccurredAt, m.Id),
                after[m.Id]
            ))
            .GroupBy(m => m.TransactionId)
            .ToDictionary(g => g.Key, g => BalancesOf(byId[g.Key], [.. g]));
    }

    /// <summary>
    /// The one statement behind a page's balances: for each of <paramref name="movementIds"/>, what its
    /// drawer held of its valuable right after it.
    /// </summary>
    /// <remarks>
    /// <para><b>One statement for every (drawer, valuable) the page shows, the drawer's balance read in
    /// it.</b> The balance and the movements it is counted back from are one read, so a fiş saved while
    /// the page loads can no longer land in the movements and miss the balance across two round trips;
    /// under read-committed snapshot the two are one snapshot.</para>
    ///
    /// <para><b>Only the page's own lines come back.</b> Per (drawer, valuable), the statement walks the
    /// asset index once, from the oldest line the page shows to the newest the drawer has, and sums as
    /// it goes: what was written after a line is the valuable's total over that walk less the running
    /// total up to the line. The lines between that a filter hides are summed where they lie, never
    /// returned — a sparse filter costs one pass over its period, not that period as rows.</para>
    ///
    /// <para><b>Written in SQL because the sum is a window.</b> EF translates no <c>OVER</c>, and the
    /// shapes LINQ can say are a sum per line of everything after it — the page's size times the
    /// drawer's history — or a round trip per valuable. The running total uses the frame SQL Server
    /// keeps in memory (<c>ROWS UNBOUNDED PRECEDING</c>).</para>
    ///
    /// <para><b>No tenant filter, and none needed.</b> A raw statement does not take the global filter;
    /// the ids are the page's movements, read through it, and every other row is joined on their own
    /// drawer, which belongs to one tenant.</para>
    ///
    /// <para>Composed, not awaited, so its SQL can be read without a server —
    /// <c>VaultHistoryPersonAndBalanceTests</c> pins the shape. Enumerate it as it stands: the statement
    /// opens with a CTE, which SQL Server takes in no subquery, so a <c>Where</c> or a <c>Count</c> added
    /// to it fails when it runs.</para>
    /// </remarks>
    internal static IQueryable<BalanceAfterRow> Read(
        IApplicationDbContext context,
        IReadOnlyCollection<int> movementIds
    )
    {
        var ids = JsonSerializer.Serialize(movementIds);

        return context.Database.SqlQuery<BalanceAfterRow>(
            $"""
            WITH [Shown] AS (
                SELECT [m].[Id], [m].[VaultId], [m].[Kind], [m].[Currency], [m].[Purity], [m].[GoldCoinId], [m].[OccurredAt]
                FROM [VaultMovements] AS [m]
                WHERE [m].[Id] IN (SELECT [Id] FROM OPENJSON({ids}) WITH ([Id] int '$'))
            ),
            [Valuables] AS (
                SELECT [VaultId], [Kind], [Currency], [Purity], [GoldCoinId], MIN([OccurredAt]) AS [Oldest]
                FROM [Shown]
                GROUP BY [VaultId], [Kind], [Currency], [Purity], [GoldCoinId]
            ),
            [Ledger] AS (
                SELECT
                    [l].[Id],
                    [b].[Quantity]
                        - SUM([l].[Quantity]) OVER (
                            PARTITION BY [v].[VaultId], [v].[Kind], [v].[Currency], [v].[Purity], [v].[GoldCoinId]
                        )
                        + SUM([l].[Quantity]) OVER (
                            PARTITION BY [v].[VaultId], [v].[Kind], [v].[Currency], [v].[Purity], [v].[GoldCoinId]
                            ORDER BY [l].[OccurredAt], [l].[Id]
                            ROWS UNBOUNDED PRECEDING
                        ) AS [Quantity]
                FROM [Valuables] AS [v]
                INNER JOIN [VaultBalances] AS [b]
                    ON [b].[VaultId] = [v].[VaultId]
                    AND [b].[Kind] = [v].[Kind]
                    AND ([b].[Currency] = [v].[Currency] OR ([b].[Currency] IS NULL AND [v].[Currency] IS NULL))
                    AND ([b].[Purity] = [v].[Purity] OR ([b].[Purity] IS NULL AND [v].[Purity] IS NULL))
                    AND ([b].[GoldCoinId] = [v].[GoldCoinId] OR ([b].[GoldCoinId] IS NULL AND [v].[GoldCoinId] IS NULL))
                INNER JOIN [VaultMovements] AS [l]
                    ON [l].[VaultId] = [v].[VaultId]
                    AND [l].[Kind] = [v].[Kind]
                    AND ([l].[Currency] = [v].[Currency] OR ([l].[Currency] IS NULL AND [v].[Currency] IS NULL))
                    AND ([l].[Purity] = [v].[Purity] OR ([l].[Purity] IS NULL AND [v].[Purity] IS NULL))
                    AND ([l].[GoldCoinId] = [v].[GoldCoinId] OR ([l].[GoldCoinId] IS NULL AND [v].[GoldCoinId] IS NULL))
                    AND [l].[OccurredAt] >= [v].[Oldest]
            )
            SELECT [Id] AS [MovementId], [Quantity]
            FROM [Ledger]
            WHERE [Id] IN (SELECT [Id] FROM [Shown])
            """
        );
    }

    private sealed record ShownMovement(
        int TransactionId,
        int MovementId,
        DrawerAsset Asset,
        MovementKey Key,
        decimal After
    );

    private static IReadOnlyList<VaultBalanceAfterDto> BalancesOf(
        TransactionHead head,
        IReadOnlyList<ShownMovement> movements
    ) =>
        head.SourceKind == VaultSourceKind.SaleDocument
            ? FisBalances(head, movements)
            : [.. movements.OrderBy(m => m.Key).Select(ForMovement)];

    /// <summary>One line per movement: a cancellation reads as the debit and then the return.</summary>
    private static VaultBalanceAfterDto ForMovement(ShownMovement movement) =>
        new(ValuableRefDto.From(movement.Asset.Asset), movement.After, $"movement:{movement.MovementId}");

    /// <summary>
    /// A fiş's legs come from its document and have no movement of their own to be matched to, so the
    /// balance is one per valuable: right after the fiş's own movements. Those stamped with the header's
    /// time are the sale; a cancellation writes later ones into the same transaction, and the fiş reads
    /// before its undoing.
    /// </summary>
    private static IReadOnlyList<VaultBalanceAfterDto> FisBalances(
        TransactionHead head,
        IReadOnlyList<ShownMovement> movements
    ) =>
        [
            .. movements
                .Where(m => m.Key.OccurredAt == head.OccurredAt)
                .GroupBy(m => m.Asset)
                .Select(a => new VaultBalanceAfterDto(
                    ValuableRefDto.From(a.Key.Asset),
                    a.MaxBy(m => m.Key)!.After,
                    LegId: null
                ))
                .OrderBy(b => b.Asset.AssetKey, StringComparer.Ordinal),
        ];
}
