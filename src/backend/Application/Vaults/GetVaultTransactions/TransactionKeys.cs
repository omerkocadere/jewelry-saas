using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultTransactions;

/// <summary>One transaction on a drawer, as the page query orders, counts and pages it.</summary>
/// <remarks>
/// <para><b>The group key is <c>(SourceId == null ? Manual : SourceKind, SourceId ?? Id)</c></b>: every
/// movement a fiş, a transfer or a cari entry wrote here is one transaction, and a hand-typed movement
/// is a transaction of its own. The page query spells that as two branches rather than one computed
/// key, and the handler re-reads it off each movement with <see cref="Of"/>; the two have to agree.</para>
///
/// <para>A class with settable members rather than a positional record, because the query orders and
/// filters on it after projecting: EF maps a member-initialised property back to its column, and has
/// no way back through a constructor argument.</para>
/// </remarks>
internal sealed class TransactionKey
{
    public VaultSourceKind Kind { get; init; }

    /// <summary>The source's id, or the movement's own id for a hand-typed row.</summary>
    public int Id { get; init; }

    /// <summary>When the transaction first touched this drawer — see <c>VaultTransactionDto.OccurredAt</c>.</summary>
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>The key a movement belongs under, read the same way the page query groups it.</summary>
    public static (VaultSourceKind Kind, int Id) Of(VaultMovement movement) =>
        movement.SourceId is { } sourceId ? (movement.SourceKind, sourceId) : (VaultSourceKind.Manual, movement.Id);
}

/// <summary>
/// The page query behind a drawer's history: which transactions a request selects, in what order.
/// </summary>
/// <remarks>
/// <para><b>Transactions are selected, ordered and counted in SQL, never movements.</b> Paging
/// movements and grouping each page afterwards splits a fiş across two pages, and a filter that picks
/// movements shows a fiş with a leg missing. So a filter selects every transaction with at least one
/// matching movement, the transaction comes back whole (the handler loads it by key), and a page is a
/// number of transactions.</para>
///
/// <para><b>Three branches, one <c>UNION ALL</c>, one round trip for the keys.</b>
/// <list type="number">
/// <item>Movements that name a source, grouped by it. The time is the earliest of <i>all</i> the
/// group's movements here, not of the ones a filter matched — a fiş cancelled on Tuesday and found by
/// a Tuesday filter still sits at Monday, where it was rung up. A filter is a semi-join onto the
/// matching movements. <c>IX_VaultMovements_VaultId_SourceKind_SourceId_OccurredAt</c> serves both
/// sides: it seeks the drawer, is already in group order, and carries every column a filter reads.</item>
/// <item>Hand-typed movements, each its own transaction, so a filter is a plain <c>WHERE</c>.</item>
/// <item>Fişler rung on this drawer that moved nothing in it — a sale paid wholly by card lands at the
/// bank, and the drawer it was rung on would otherwise never list it. Only without an asset or type
/// filter: such a fiş has no movement here for either to match. A date range still applies, to the
/// fiş's own time.</item>
/// </list></para>
///
/// <para><b>Composed, not hand-written.</b> Every branch reads through the <c>DbSet</c>s, so the global
/// tenant filter applies to each of them exactly as it does everywhere else — a hand-written CTE
/// would have to restate it.</para>
/// </remarks>
internal static class TransactionKeys
{
    public static IQueryable<TransactionKey> For(IApplicationDbContext context, GetVaultTransactionsQuery request)
    {
        var drawer = context.VaultMovements.Where(m => m.VaultId == request.VaultId);

        var toExclusive = request.To?.EndOfDayExclusive();
        var asset = request.Asset();

        var matching = drawer
            .WhereIf(request.MovementType, m => m.MovementType == request.MovementType!.Value)
            .WhereIf(request.From, m => m.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, m => m.OccurredAt < toExclusive!.Value)
            .WhereIf(asset is not null, ValuableFilters.Movement(asset));

        var sourced = drawer
            .Where(m => m.SourceId != null)
            .GroupBy(m => new { m.SourceKind, m.SourceId })
            .Select(g => new TransactionKey
            {
                Kind = g.Key.SourceKind,
                Id = g.Key.SourceId!.Value,
                OccurredAt = g.Min(m => m.OccurredAt),
            })
            .WhereIf(request.NarrowsMovements, k => matching.Any(m => m.SourceKind == k.Kind && m.SourceId == k.Id));

        var handTyped = matching
            .Where(m => m.SourceId == null)
            .Select(m => new TransactionKey
            {
                Kind = VaultSourceKind.Manual,
                Id = m.Id,
                OccurredAt = m.OccurredAt,
            });

        var keys = sourced.Concat(handTyped);

        if (request.NarrowsByWhatMoved)
            return keys;

        var rungHereMovingNothing = context
            .SaleDocuments.Where(d => d.VaultId == request.VaultId)
            .WhereIf(request.From, d => d.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, d => d.OccurredAt < toExclusive!.Value)
            .Where(d => !drawer.Any(m => m.SourceKind == VaultSourceKind.SaleDocument && m.SourceId == d.Id))
            .Select(d => new TransactionKey
            {
                Kind = VaultSourceKind.SaleDocument,
                Id = d.Id,
                OccurredAt = d.OccurredAt,
            });

        return keys.Concat(rungHereMovingNothing);
    }

    /// <summary>
    /// Newest or oldest first, with the kind and the id breaking a tie in the same direction.
    /// </summary>
    /// <remarks>
    /// Typed rather than handed to the dynamic <c>OrderBy</c> helper: the validator admits exactly two
    /// sort strings, and the tie-break — what keeps a page boundary from dropping or repeating a
    /// transaction when two share a second — has to follow the direction the reader picked, which a
    /// sort string taken as-is cannot say.
    /// </remarks>
    public static IOrderedQueryable<TransactionKey> Ordered(
        this IQueryable<TransactionKey> keys,
        bool oldestFirst
    ) =>
        oldestFirst
            ? keys.OrderBy(k => k.OccurredAt).ThenBy(k => k.Kind).ThenBy(k => k.Id)
            : keys.OrderByDescending(k => k.OccurredAt).ThenByDescending(k => k.Kind).ThenByDescending(k => k.Id);
}
