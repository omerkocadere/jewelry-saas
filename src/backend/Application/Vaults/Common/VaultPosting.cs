using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Puts a movement into a drawer: finds or opens the transaction it belongs to, checks the drawer may
/// hold it, finds or opens the balance row it moves, applies it, and queues all of it for the same
/// <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The single writer, so that a movement and the quantity it moved are always one fact. A
/// drawer balance that survives without the movement explaining it is exactly what the ledger
/// promises cannot happen, and it only takes one caller forgetting the second half.</para>
///
/// <para><b>Transactions first.</b> A caller asks <see cref="EnsureTransactionAsync"/> for the header
/// of its source on the drawer, creates its lines into it and hands each to <see cref="ApplyAsync"/>.
/// A reversal needs no header of its own: <see cref="VaultMovement.Reverse"/> puts it in the
/// original's.</para>
///
/// <para><b>Nothing is valued here.</b> A movement is a quantity; what a fiş line was worth is on the
/// fiş. A reversal is the original's quantity the other way and needs nothing else to land the drawer
/// where it was.</para>
///
/// <para><b>Already-tracked rows come first</b>, for transactions and balances alike. One fiş can carry
/// two lira tenders, and a second database lookup would return a fresh untracked row for a balance
/// this unit of work has already changed — EF would then insert a duplicate against the unique index,
/// or apply only the last movement. A header opened a line ago has no row to find at all. <c>Local</c>
/// is what keeps a multi-line document adding up, and in one transaction.</para>
///
/// <para>A service rather than a static helper because the vault cache has to survive across the calls
/// within one unit of work. Scoped, alongside the <see cref="IApplicationDbContext"/> it writes
/// through.</para>
/// </remarks>
internal sealed class VaultPosting(IApplicationDbContext context)
{
    /// <summary>The vaults this unit of work has posted into, so the kind rule costs no extra read.</summary>
    /// <remarks>
    /// Entities, and safe as entities because this cache is only ever <i>read</i>. A replay's
    /// <c>ChangeTracker.Clear</c> would leave a detached vault here, and a detached entity answers reads
    /// normally; what it cannot do is persist, which nothing asks of it.
    /// </remarks>
    private readonly Dictionary<int, Vault?> _vaults = [];

    /// <summary>
    /// The vault a movement is going into, or <c>null</c> when the tenant has no such vault.
    /// </summary>
    /// <remarks>
    /// <c>Local</c> first, like every other lookup here: every caller has already loaded the vault it
    /// is writing to — through <c>VaultAccess.FindWritableAsync</c>, a settlement-account dictionary,
    /// or a transfer's two ends — so in practice this issues no query at all.
    /// </remarks>
    private async Task<Vault?> VaultOfAsync(int vaultId, CancellationToken cancellationToken)
    {
        if (_vaults.TryGetValue(vaultId, out var cached))
            return cached;

        var vault =
            context.Vaults.Local.FirstOrDefault(v => v.Id == vaultId)
            ?? await context.Vaults.FirstOrDefaultAsync(v => v.Id == vaultId, cancellationToken);

        _vaults[vaultId] = vault;

        return vault;
    }

    /// <summary>
    /// The transaction a source has on a drawer — the one it already has there, or a new one from
    /// <paramref name="occurredAt"/>.
    /// </summary>
    /// <param name="sourceId">
    /// <c>null</c> for a hand-typed movement, which always gets a transaction of its own; the saved id of
    /// the fiş, transfer or cari entry otherwise.
    /// </param>
    /// <param name="occurredAt">
    /// The time a new transaction starts at. An existing one keeps its own: a transfer sent back or a
    /// fiş cancelled days later is still listed where it began.
    /// </param>
    /// <remarks>
    /// <para>Every line of one source on one drawer shares the header this returns — tracked headers
    /// are searched before the database, so two lines in one unit of work find the same one.</para>
    ///
    /// <para>Also the whole write for a fiş's own drawer: every completed fiş has a transaction there,
    /// even one paid wholly by card that moves nothing in it, so the drawer it was rung on lists it.</para>
    /// </remarks>
    public async Task<VaultTransaction> EnsureTransactionAsync(
        int vaultId,
        VaultSourceKind sourceKind,
        int? sourceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        if (sourceId is { } id)
        {
            // Compared as a plain int, so the database lookup is `SourceId = @id` — a predicate the
            // filtered unique index can answer — rather than EF's null-compensating form.
            var existing =
                context.VaultTransactions.Local.FirstOrDefault(t =>
                    t.VaultId == vaultId && t.SourceKind == sourceKind && t.SourceId == id
                )
                ?? await context.VaultTransactions.FirstOrDefaultAsync(
                    t => t.VaultId == vaultId && t.SourceKind == sourceKind && t.SourceId == id,
                    cancellationToken
                );

            if (existing is not null)
                return existing;
        }

        var opened = VaultTransaction.Open(vaultId, sourceKind, sourceId, occurredAt);
        context.VaultTransactions.Add(opened);

        return opened;
    }

    /// <summary>
    /// Tracks every balance row of <paramref name="vaultIds"/>, in one query, so the <c>Local</c> lookup
    /// in <see cref="ApplyAsync"/> hits for each line that follows.
    /// </summary>
    /// <remarks>
    /// Called by every writer that posts more than one line, before its first. Left out, each distinct
    /// valuable costs its own round trip while the transaction holds write locks on a drawer the next
    /// seller is waiting on — a ten-line fiş, ten of them.
    /// </remarks>
    public Task LoadBalancesAsync(IReadOnlyCollection<int> vaultIds, CancellationToken cancellationToken) =>
        context.VaultBalances.Where(b => vaultIds.Contains(b.VaultId)).LoadAsync(cancellationToken);

    /// <summary>Puts one movement into its drawer, as a line of its transaction.</summary>
    /// <returns>
    /// <see cref="VaultErrors.BankHoldsOnlyItsOwnMoney"/> when the vault cannot hold the valuable at
    /// all, and <see cref="VaultErrors.InsufficientQuantity"/> when the drawer does not hold enough to
    /// take the movement out. Both are state conflicts, not validation failures: the request was well
    /// formed, and the second would have worked a minute ago.
    /// </returns>
    public async Task<Result> ApplyAsync(VaultMovement movement, CancellationToken cancellationToken)
    {
        var asset = movement.Asset;

        // A bank account holds only its own money, and that is asked here rather than at each caller:
        // it was written at two of the six posting paths, and the four that forgot it accepted 22-ayar
        // hurda into a Garanti account. VaultBalance keeps a row for every valuable a vault has ever
        // held, so the mistake outlives its correction.
        //
        // Both directions: a departure the account could never have held describes a balance that never
        // existed. CreateVaultTransferCommand still asks the same question up front, because it can see
        // the far end of the transfer and this cannot.
        if (await VaultOfAsync(movement.VaultId, cancellationToken) is { } vault && !vault.Holds(asset))
            return Result.Failure(VaultErrors.BankHoldsOnlyItsOwnMoney);

        var balance =
            context.VaultBalances.Local.FirstOrDefault(b => b.VaultId == movement.VaultId && b.Asset == asset)
            ?? await context.VaultBalances.FirstOrDefaultAsync(
                b =>
                    b.VaultId == movement.VaultId
                    && b.Kind == asset.Kind
                    && b.Currency == asset.Currency
                    && b.Purity == asset.Purity
                    && b.GoldCoinId == asset.GoldCoinId,
                cancellationToken
            );

        if (balance is null)
        {
            balance = VaultBalance.Open(movement.VaultId, asset);
            context.VaultBalances.Add(balance);
        }

        if (!balance.TryApply(movement))
            return Result.Failure(VaultErrors.InsufficientQuantity);

        // Written even when the batch brings it back to where it started, so every posting collides with
        // every other on the rows it touched. Two "Düzelt"s of one ₺500 entry — the same ₺500 back out
        // and in, only the date fixed — net to nought on the lira row; left unwritten, no row version
        // would tell them apart and both would take the entry back. EF happened to mark the row anyway,
        // because the next line's Local lookup runs change detection — an accident nothing should rest on.
        var tracked = context.Entry(balance);
        if (tracked.State is EntityState.Unchanged)
            tracked.Property(b => b.Quantity).IsModified = true;

        context.VaultMovements.Add(movement);
        return Result.Success();
    }

    /// <summary>
    /// Puts <paramref name="movements"/> into their drawers, everything arriving before anything
    /// leaving, and stops at the first one refused.
    /// </summary>
    /// <remarks>
    /// <para><b>The order is what lets a batch be judged on its net.</b> Taking back a ₺500 withdrawal
    /// and recording the ₺5.000 one it should have been is ₺4.500 out of the drawer overall; posted
    /// withdrawal-first, a drawer holding ₺4.600 would refuse the ₺5.000 before the ₺500 came back. With
    /// every arrival applied first the balance only falls afterwards, so it never dips below where it
    /// ends — and a refusal means the drawer really cannot cover the net.</para>
    ///
    /// <para>Stable, so the lines of one entry keep the order they were typed in.</para>
    /// </remarks>
    public async Task<Result> ApplyAllAsync(IEnumerable<VaultMovement> movements, CancellationToken cancellationToken)
    {
        foreach (var movement in movements.OrderByDescending(m => m.Quantity > 0m))
        {
            var posted = await ApplyAsync(movement, cancellationToken);
            if (posted.IsFailure)
                return posted;
        }

        return Result.Success();
    }

    /// <summary>
    /// Every line a source wrote, on every drawer and account it touched — the lines a cancellation has
    /// to take back.
    /// </summary>
    /// <remarks>
    /// <para><b>Off the drawers' own history, not off the document.</b> A line of a fiş says what was
    /// agreed, a movement what actually moved, and where: what has to come back out is wherever it
    /// went, which only these rows record.</para>
    ///
    /// <para><b>Read with their transactions</b>, tracked, so <see cref="VaultMovement.Reverse"/> can
    /// put each undo in the block it undoes. <b>And materialised:</b> each reversal joins its
    /// transaction's <see cref="VaultTransaction.Movements"/> as it is posted, and enumerating that
    /// collection while it grows would reverse the reversals.</para>
    ///
    /// <para>Reversal lines are among them when the source has been taken back before. Which of the
    /// lines count is the caller's to say — a fiş leaves them out, a label reads one as "already put
    /// back" — so nothing is filtered here.</para>
    /// </remarks>
    public async Task<List<VaultMovement>> MovementsOfAsync(
        VaultSourceKind sourceKind,
        int sourceId,
        CancellationToken cancellationToken
    )
    {
        var transactions = await context
            .VaultTransactions.Include(t => t.Movements)
            .Where(t => t.SourceKind == sourceKind && t.SourceId == sourceId)
            .ToListAsync(cancellationToken);

        return [.. transactions.SelectMany(t => t.Movements)];
    }

    /// <summary>
    /// Takes <paramref name="originals"/> back: the same quantity the other way for each, in the
    /// transaction it undoes, stamped with <paramref name="movementContext"/>.
    /// </summary>
    /// <param name="originals">
    /// The lines to undo, from <see cref="MovementsOfAsync"/> — read with their transactions, and already
    /// narrowed to the ones the caller means. None is nothing to do.
    /// </param>
    /// <returns>
    /// What <see cref="ApplyAllAsync"/> answers. <see cref="VaultErrors.InsufficientQuantity"/> means a
    /// drawer has already let go of what the source put into it: taking it back would drive the balance
    /// below nothing, which is metal that is not there. What that means for a fiş, a purchase or a label
    /// is the caller's to say.
    /// </returns>
    /// <remarks>
    /// The one way a document is taken back out of the drawers, so that the three things every undo
    /// needs cannot be done in two ways: the balances read off the lines' own drawers rather than the
    /// document's — it is undone wherever it went — and in one query (<see cref="LoadBalancesAsync"/>);
    /// each line reversed by <see cref="VaultMovement.Reverse"/>; and arrivals posted first, so a source
    /// that both took a çeyrek in and gave one out is judged on its net.
    /// </remarks>
    public async Task<Result> ReverseAsync(
        IReadOnlyCollection<VaultMovement> originals,
        VaultMovementContext movementContext,
        CancellationToken cancellationToken
    )
    {
        if (originals.Count == 0)
            return Result.Success();

        await LoadBalancesAsync([.. originals.Select(m => m.VaultId).Distinct()], cancellationToken);

        return await ApplyAllAsync(originals.Select(original => original.Reverse(movementContext)), cancellationToken);
    }
}
