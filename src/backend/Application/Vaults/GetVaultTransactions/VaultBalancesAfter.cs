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

/// <summary>A movement of one valuable, as far as a running balance needs to know it.</summary>
internal readonly record struct LedgerMovement(MovementKey Key, decimal Quantity);

/// <summary>One valuable in one drawer — what a balance is a balance of.</summary>
internal readonly record struct DrawerAsset(int VaultId, ValuableRef Asset);

/// <summary>
/// What a drawer held of a valuable right after a transaction moved it — the history's "bakiye".
/// </summary>
/// <remarks>
/// <para><b>Counted back from the balance the drawer holds now, never forward from the start.</b>
/// <c>VaultBalance</c> already says what is in the drawer, so what it held after any movement is that
/// minus everything written after it. A page deep in the history therefore reads only the movements of
/// the valuables it shows, from its oldest line to its newest, and what was written after them as the
/// one sum it comes to — one read per valuable, over one index — and never the drawer's whole past, nor
/// everything since.</para>
///
/// <para><b>Per drawer, so a page of several drawers keeps each one's own.</b> A balance is what <i>a</i>
/// drawer holds, never the shop's: the page's blocks are grouped by the (drawer, valuable) they moved
/// and each group is counted back from its own drawer's balance. A transfer is two blocks, one in each
/// drawer, and reads the debit in one and the credit in the other. A page costs one read per
/// (drawer, valuable) it shows — a handful, since a shop has few drawers and a page few valuables.</para>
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
    /// <summary>
    /// The balance after each movement of a valuable, counted back from the balance after the newest of them.
    /// </summary>
    /// <param name="afterNewest">
    /// What the drawer held of this valuable right after the newest of <paramref name="movements"/>: what it
    /// holds now, less everything written since.
    /// </param>
    /// <param name="movements">
    /// Every movement of the valuable from the oldest one the page shows to the newest it shows — the ones
    /// between them that the page does not show as well — in any order.
    /// </param>
    public static IReadOnlyDictionary<MovementKey, decimal> AfterEach(
        decimal afterNewest,
        IEnumerable<LedgerMovement> movements
    )
    {
        var after = new Dictionary<MovementKey, decimal>();
        var running = afterNewest;

        // Newest first: each step back takes that movement's quantity off.
        foreach (var movement in movements.OrderByDescending(m => m.Key))
        {
            after[movement.Key] = running;
            running -= movement.Quantity;
        }

        return after;
    }

    /// <summary>The balances of a page: per movement for a movement block, per valuable for a fiş.</summary>
    /// <param name="pageMovements">
    /// Every movement of the page's transactions, each in its own drawer — the rows the handler has already
    /// read to draw the blocks, so which valuables the page moved, and when, is not asked of the database
    /// a second time.
    /// </param>
    public static async Task<IReadOnlyDictionary<int, IReadOnlyList<VaultBalanceAfterDto>>> ForPageAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TransactionHead> heads,
        IReadOnlyCollection<VaultMovement> pageMovements,
        CancellationToken cancellationToken
    )
    {
        var shown = pageMovements
            .Select(m => new ShownMovement(
                m.VaultTransactionId,
                m.Id,
                new DrawerAsset(m.VaultId, m.Asset),
                new MovementKey(m.OccurredAt, m.Id)
            ))
            .ToList();

        if (shown.Count == 0)
            return new Dictionary<int, IReadOnlyList<VaultBalanceAfterDto>>();

        var byId = heads.ToDictionary(h => h.Id);
        var vaultIds = heads.Select(h => h.VaultId).Distinct().ToList();

        var holdings = (
            await context
                .VaultBalances.AsNoTracking()
                .Where(b => vaultIds.Contains(b.VaultId))
                .ToListAsync(cancellationToken)
        ).ToDictionary(b => new DrawerAsset(b.VaultId, b.Asset), b => b.Quantity);

        var afterByAsset = new Dictionary<DrawerAsset, IReadOnlyDictionary<MovementKey, decimal>>();

        // One read per valuable the page shows in each drawer, seeking the (drawer, valuable, date) index.
        foreach (var group in shown.GroupBy(m => m.Asset))
        {
            if (!holdings.TryGetValue(group.Key, out var current))
                continue;

            var span = await Span(context, group.Key, group.Min(m => m.Key), group.Max(m => m.Key))
                .ToListAsync(cancellationToken);

            // The span holds the lines the page shows, so it is never empty; a ledger line is never deleted.
            afterByAsset[group.Key] = AfterEach(
                current - span[0].WrittenSince,
                span.Select(m => new LedgerMovement(new MovementKey(m.OccurredAt, m.Id), m.Quantity))
            );
        }

        return shown
            .Where(m => afterByAsset.ContainsKey(m.Asset))
            .GroupBy(m => m.TransactionId)
            .ToDictionary(g => g.Key, g => BalancesOf(byId[g.Key], [.. g], afterByAsset));
    }

    /// <summary>A movement of a span, with what everything written after the span comes to.</summary>
    /// <param name="WrittenSince">The same figure on every row: the sum of the valuable's movements after the span's newest.</param>
    internal sealed record SpanLine(DateTimeOffset OccurredAt, int Id, decimal Quantity, decimal WrittenSince);

    /// <summary>
    /// The read behind one (drawer, valuable) of a page: its movements from <paramref name="oldest"/> to
    /// <paramref name="newest"/>, each carrying what everything written after <paramref name="newest"/>
    /// comes to.
    /// </summary>
    /// <remarks>
    /// <para><b>The lines only between the two.</b> Those the page does not show among them are read as
    /// well — each moved the balance the next one is counted back from — but nothing older, and nothing
    /// newer.</para>
    ///
    /// <para><b>Everything newer is one figure, summed where it lies.</b> Read as rows, a page of last
    /// year's lines carried every movement of the valuable since back with it. The sum rides on each row
    /// rather than in a read of its own, so a valuable still costs the page one round trip; both halves
    /// range over the index that leads with the drawer and the valuable and carries the quantity.</para>
    ///
    /// <para>Composed, not awaited, so its SQL can be read without a server —
    /// <c>VaultHistoryPersonAndBalanceTests</c> pins the shape.</para>
    /// </remarks>
    internal static IQueryable<SpanLine> Span(
        IApplicationDbContext context,
        DrawerAsset of,
        MovementKey oldest,
        MovementKey newest
    )
    {
        var vaultId = of.VaultId;
        var ofAsset = context
            .VaultMovements.AsNoTracking()
            .Where(m => m.VaultId == vaultId)
            .Where(ValuableFilters.Movement(of.Asset));

        var writtenSince = ofAsset.Where(m =>
            m.OccurredAt > newest.OccurredAt || (m.OccurredAt == newest.OccurredAt && m.Id > newest.Id)
        );

        return ofAsset
            .Where(m => m.OccurredAt > oldest.OccurredAt || (m.OccurredAt == oldest.OccurredAt && m.Id >= oldest.Id))
            .Where(m => m.OccurredAt < newest.OccurredAt || (m.OccurredAt == newest.OccurredAt && m.Id <= newest.Id))
            .Select(m => new SpanLine(m.OccurredAt, m.Id, m.Quantity, writtenSince.Sum(later => later.Quantity)));
    }

    private sealed record ShownMovement(int TransactionId, int MovementId, DrawerAsset Asset, MovementKey Key);

    private static IReadOnlyList<VaultBalanceAfterDto> BalancesOf(
        TransactionHead head,
        IReadOnlyList<ShownMovement> movements,
        IReadOnlyDictionary<DrawerAsset, IReadOnlyDictionary<MovementKey, decimal>> afterByAsset
    ) =>
        head.SourceKind == VaultSourceKind.SaleDocument
            ? FisBalances(head, movements, afterByAsset)
            : [.. movements.OrderBy(m => m.Key).Select(m => ForMovement(m, afterByAsset))];

    /// <summary>One line per movement: a cancellation reads as the debit and then the return.</summary>
    private static VaultBalanceAfterDto ForMovement(
        ShownMovement movement,
        IReadOnlyDictionary<DrawerAsset, IReadOnlyDictionary<MovementKey, decimal>> afterByAsset
    ) =>
        new(
            ValuableRefDto.From(movement.Asset.Asset),
            afterByAsset[movement.Asset][movement.Key],
            $"movement:{movement.MovementId}"
        );

    /// <summary>
    /// A fiş's legs come from its document and have no movement of their own to be matched to, so the
    /// balance is one per valuable: right after the fiş's own movements. Those stamped with the header's
    /// time are the sale; a cancellation writes later ones into the same transaction, and the fiş reads
    /// before its undoing.
    /// </summary>
    private static IReadOnlyList<VaultBalanceAfterDto> FisBalances(
        TransactionHead head,
        IReadOnlyList<ShownMovement> movements,
        IReadOnlyDictionary<DrawerAsset, IReadOnlyDictionary<MovementKey, decimal>> afterByAsset
    ) =>
        [
            .. movements
                .Where(m => m.Key.OccurredAt == head.OccurredAt)
                .GroupBy(m => m.Asset)
                .Select(a => new VaultBalanceAfterDto(
                    ValuableRefDto.From(a.Key.Asset),
                    afterByAsset[a.Key][a.Max(m => m.Key)],
                    LegId: null
                ))
                .OrderBy(b => b.Asset.AssetKey, StringComparer.Ordinal),
        ];
}
