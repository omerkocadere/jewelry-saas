using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultTransactions;

/// <summary>
/// The history of the drawers, a transaction at a time — Kasa Hareketleri.
/// </summary>
/// <remarks>
/// <para>Every fiş, transfer, cari entry and hand-typed movement that touched a drawer, each as one
/// block with all its legs and — for a reader who may know — what the fiş earned. Paged, filtered and
/// sorted by the drawers' <see cref="VaultTransaction"/> headers, so a block is never split and never
/// shown with a leg missing, and a page costs the same on a drawer of any age; see
/// <see cref="GetVaultTransactionsQueryHandler.Heads"/>.</para>
///
/// <para><b>One drawer's, or every one the reader may work.</b> Which drawers is
/// <see cref="VaultScope"/>'s answer, settled in the handler from the drawers' assignments; the query
/// is open to every tenant role. <b>A transaction is a block of one drawer's ledger</b>, so on the
/// history of several the same transfer is two blocks — one in each drawer — with the same number, each
/// with its own balances; a fiş is one, on the drawer it was rung on.</para>
/// </remarks>
public sealed record GetVaultTransactionsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<VaultTransactionDto>>,
        ITenantScoped,
        IVaultScope
{
    /// <summary>
    /// Transaction time, the one column a history of blocks sorts by — see <see cref="QueryParamsBase.SortableBy"/>.
    /// The validator narrows it to <see cref="NewestFirst"/> and <see cref="OldestFirst"/> as written.
    /// </summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("occurredAt");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <summary>The default order: the latest transaction first.</summary>
    public const string NewestFirst = "occurredAt desc";

    /// <summary>The one other order a drawer's history can be read in.</summary>
    public const string OldestFirst = "occurredAt asc";

    /// <summary>One vault. Absent, the history covers every drawer the reader may work.</summary>
    /// <remarks>
    /// Nullable because minimal-API binding makes a non-nullable value type on an
    /// <c>[AsParameters]</c> record <i>required</i> — the request is rejected before any initialiser runs.
    /// </remarks>
    public int? VaultId { get; init; }

    /// <summary>One store's drawers. Only narrows: beside a <see cref="VaultId"/>, the vault must stand in it.</summary>
    public int? StoreId { get; init; }

    /// <summary>
    /// Selects the transactions with at least one movement of this type — a cancelled fiş, say, by its
    /// reversal — and returns each of them whole.
    /// </summary>
    /// <remarks>
    /// Nullable because minimal-API binding makes a non-nullable value type on an
    /// <c>[AsParameters]</c> record <i>required</i> — the request is rejected before any initialiser runs.
    /// </remarks>
    public VaultMovementType? MovementType { get; init; }

    /// <summary>Selects the transactions at least one of whose movements this person recorded.</summary>
    /// <remarks>
    /// <para>The user's id, never the name: the name on a movement is a snapshot, kept so the history
    /// reads after the seller leaves, and two people can share one. The ids to ask with come from
    /// <c>GetVaultActorsQuery</c>, so a person who has left is still one to choose.</para>
    ///
    /// <para>A movement written by the system itself has no actor and matches nobody. A fiş paid wholly
    /// by card writes no movement here, so — like the type and the valuable — a person never finds it.</para>
    /// </remarks>
    public int? ActorId { get; init; }

    /// <summary>The "Hareket No" the history prints — what a customer, a slip or a colleague reads out.</summary>
    /// <remarks>
    /// <para>A letter and an id (<c>T14</c>, <c>A21</c>, <c>M199</c>) names that one transaction; the
    /// beginning of a fiş's number (<c>2026-0012</c>) names every fiş that starts so. See
    /// <see cref="TransactionNumber.Narrow"/>.</para>
    ///
    /// <para>It narrows the transactions themselves, not what they moved, so it meets the other filters
    /// like any other — a number and a type name the transaction only if it has that movement — and
    /// finds a fiş that moved nothing on this drawer, which the type, valuable and person never do.</para>
    /// </remarks>
    public string? Number { get; init; }

    /// <summary>The first day a matching movement may fall on.</summary>
    /// <remarks>
    /// <para>A transaction found by a movement inside the range keeps its own time: a fiş cancelled
    /// today and found by today's date is still listed at the day it was rung up.</para>
    ///
    /// <para>With nothing but a date narrowing the list, a transaction's own time counts as well — a
    /// fiş paid wholly by card has no movement on its drawer to be found by.</para>
    /// </remarks>
    public DateTimeOffset? From { get; init; }

    /// <summary>The last day, inclusive.</summary>
    public DateTimeOffset? To { get; init; }

    // ── Which valuable, as its four columns ──────────────────────────────────
    /// <summary>The valuable's kind; the three below it are its discriminators.</summary>
    /// <remarks>
    /// <para><b>The four columns, never an <c>AssetKey</c> string.</b> The key is a switch over these
    /// four; filtering on it in SQL would mean a CASE chain nobody keeps in step with
    /// <see cref="ValuableRef"/>, or a second parser of a format the domain owns. The client sends back
    /// what <c>GetVaultAssetsQuery</c> handed it and never spells a key itself.</para>
    ///
    /// <para><b>Three of the four are always null, and that is not fragile.</b>
    /// <see cref="ValuableRef.IsValid"/> guarantees exactly one discriminator per valuable, and the
    /// validator refuses anything else.</para>
    /// </remarks>
    public ValuableKind? AssetKind { get; init; }

    public SettlementUnit? AssetCurrency { get; init; }

    public Karat? AssetPurity { get; init; }

    public int? AssetGoldCoinId { get; init; }

    /// <summary>The four columns as one thing, or <c>null</c> when the list is unfiltered by valuable.</summary>
    internal ValuableRef? Asset() =>
        AssetKind is { } kind ? ValuableRef.From(kind, AssetCurrency, AssetPurity, AssetGoldCoinId) : null;

    /// <summary>A filter on what moved — its type, its valuable or who recorded it — which a fiş that moved nothing here cannot match.</summary>
    internal bool NarrowsByWhatMoved => MovementType is not null || AssetKind is not null || ActorId is not null;

    /// <summary>A date range, on either end.</summary>
    internal bool NarrowsByDate => From is not null || To is not null;

    internal bool IsOldestFirst => string.Equals(OrderBy?.Trim(), OldestFirst, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One transaction of a page, as its header reads — all the page query returns.</summary>
/// <param name="Id">The header's id: the transaction's id on its drawer.</param>
/// <param name="VaultId">The drawer the header belongs to — the same on every head of a one-drawer page.</param>
/// <param name="SourceId"><c>null</c> for a hand-typed movement.</param>
internal sealed record TransactionHead(
    int Id,
    int VaultId,
    VaultSourceKind SourceKind,
    int? SourceId,
    DateTimeOffset OccurredAt
)
{
    /// <summary>The id the transaction is numbered by: its source's, or its own for a hand-typed one.</summary>
    public int NumberedBy => SourceId ?? Id;
}

internal sealed class GetVaultTransactionsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultTransactionsQuery, PaginatedList<VaultTransactionDto>>
{
    public async Task<Result<PaginatedList<VaultTransactionDto>>> Handle(
        GetVaultTransactionsQuery request,
        CancellationToken cancellationToken
    )
    {
        var scope = await VaultScope.ResolveAsync(context, currentUser, request, cancellationToken);

        if (scope.IsFailure)
            return Result.Failure<PaginatedList<VaultTransactionDto>>(scope.Error);

        // A scope with no drawer in it lists nothing: `Contains` over an empty list is `1 = 0`.
        var page = await Heads(context, request, scope.Value).PageByAsync(request, cancellationToken);

        if (page.Items.Count == 0)
            return Result.Success(
                new PaginatedList<VaultTransactionDto>([], page.TotalCount, page.PageNumber, page.PageSize)
            );

        // Read once and handed to both: the blocks are drawn from these rows, and the balances are counted
        // from the same ones.
        var movements = await MovementsOfAsync(page.Items, cancellationToken);

        var content = await LoadAsync(page.Items, movements, cancellationToken);
        var balances = await VaultBalancesAfter.ForPageAsync(context, page.Items, movements, cancellationToken);

        // Built in full and then gated: what a seller may read is EarningsConfidentiality's decision,
        // never a ternary here.
        return Result.Success(
            page.Map(head =>
                EarningsConfidentiality.Redact(
                    content.Transaction(head, balances.GetValueOrDefault(head.Id) ?? []),
                    currentUser.CanSeeEarnings
                )
            )
        );
    }

    /// <summary>
    /// The page query: the transaction headers of the scope's drawers a request selects, in the order it
    /// asked for.
    /// </summary>
    /// <remarks>
    /// <para><b>Headers are selected, ordered, counted and paged — never movements.</b> A page is a
    /// range of <c>(VaultId, OccurredAt, Id)</c> read in either direction, and nothing is grouped. It is
    /// offset paging: the count and the skip walk the scope's headers along the index — one seek a
    /// drawer, merged by time, and a tenant has a handful — which a tenant's volume keeps cheap, but no
    /// movement is read until the page is chosen. A block comes back whole because the handler loads it
    /// by its header afterwards.</para>
    ///
    /// <para><b>A filter selects the transactions with at least one matching movement</b>, every filter
    /// on the same movement — "a reversal on the 15th" is one movement that is both. The matching
    /// movements are found through their own indexes, by valuable or by date, and hand back their
    /// transaction ids, so a filter costs what it matches. A fiş paid wholly by card has no movement
    /// here, so a type or valuable filter never lists it; a date alone finds it by its header's own
    /// time, the other half of the date filter.</para>
    ///
    /// <para><b>The tie-break is the header's id, in the direction asked</b>, so two transactions in the
    /// same second never swap places across a page boundary. A header's id is unique across drawers,
    /// so it breaks a tie between two drawers' blocks the same way.</para>
    ///
    /// <para><b>The drawers are a list the handler has already settled</b> (<see cref="VaultScope"/>),
    /// never a store or a vault id this query reads for itself: this is the one place the rule "which
    /// drawers may this reader see" is not asked, so it cannot be asked wrongly.</para>
    ///
    /// <para>Composed through the <c>DbSet</c>s, so the global tenant filter applies to every part of it
    /// exactly as it does everywhere else.</para>
    /// </remarks>
    internal static IQueryable<TransactionHead> Heads(
        IApplicationDbContext context,
        GetVaultTransactionsQuery request,
        IReadOnlyList<int> vaultIds
    )
    {
        var toExclusive = request.To?.EndOfDayExclusive();
        var asset = request.Asset();

        var matchingMovements = context
            .VaultMovements.Where(m => vaultIds.Contains(m.VaultId))
            .WhereIf(request.MovementType, m => m.MovementType == request.MovementType!.Value)
            .WhereIf(request.ActorId, m => m.ActorId == request.ActorId!.Value)
            .WhereIf(request.From, m => m.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, m => m.OccurredAt < toExclusive!.Value)
            .WhereIf(asset is not null, ValuableFilters.Movement(asset))
            .Select(m => m.VaultTransactionId);

        var drawer = context.VaultTransactions.Where(t => vaultIds.Contains(t.VaultId));

        // A UNION ALL rather than an OR: each side seeks its own index, where an OR of the header's
        // time and a subquery reads every header the drawer has.
        var selected = request.NarrowsByWhatMoved
            ? matchingMovements
            : drawer
                .WhereIf(request.From, t => t.OccurredAt >= request.From!.Value)
                .WhereIf(toExclusive, t => t.OccurredAt < toExclusive!.Value)
                .Select(t => t.Id)
                .Concat(matchingMovements);

        var headers = drawer.WhereIf(request.NarrowsByWhatMoved || request.NarrowsByDate, t => selected.Contains(t.Id));

        // The number is a fact of the header itself, so it narrows the headers directly and meets every
        // filter above as an AND — the one thing that selects by the transaction rather than a movement.
        headers = TransactionNumber.Narrow(headers, context.SaleDocuments, request.Number);

        var ordered = request.IsOldestFirst
            ? headers.OrderBy(t => t.OccurredAt).ThenBy(t => t.Id)
            : headers.OrderByDescending(t => t.OccurredAt).ThenByDescending(t => t.Id);

        return ordered.Select(t => new TransactionHead(t.Id, t.VaultId, t.SourceKind, t.SourceId, t.OccurredAt));
    }

    /// <summary>Every movement of the page's transactions, each in its own drawer — one read.</summary>
    /// <remarks>
    /// By header, whatever its kind: a movement belongs to its transaction, so a kind added tomorrow
    /// still arrives with its lines. A fiş's are among them although its legs come from its document:
    /// the balance right after it is counted from them (<see cref="VaultBalancesAfter"/>).
    /// </remarks>
    private async Task<List<VaultMovement>> MovementsOfAsync(
        IReadOnlyCollection<TransactionHead> heads,
        CancellationToken cancellationToken
    )
    {
        var headIds = heads.Select(h => h.Id).ToList();

        return await context
            .VaultMovements.AsNoTracking()
            .Where(m => headIds.Contains(m.VaultTransactionId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Everything the page's transactions are drawn from, in a fixed number of reads.</summary>
    /// <param name="movements">The page's movements, already read (<see cref="MovementsOfAsync"/>).</param>
    /// <remarks>
    /// <para><b>Per kind, never per transaction.</b> The fişler with their lines, the transfers and cari
    /// entries behind the rest, and one read for every vault name any of it mentions — each skipped when
    /// the page holds none of that kind.</para>
    ///
    /// <para><b>A fiş comes from its document, whole.</b> None of its movements is a leg: the document
    /// says what crossed the counter wherever it landed, and a reversal is the fiş's status.</para>
    ///
    /// <para><b>Everything else from its own movements</b>, whatever its kind.</para>
    /// </remarks>
    private async Task<PageContent> LoadAsync(
        IReadOnlyCollection<TransactionHead> heads,
        IReadOnlyCollection<VaultMovement> movements,
        CancellationToken cancellationToken
    )
    {
        var fisIds = SourceIdsOf(heads, VaultSourceKind.SaleDocument);
        var transferIds = SourceIdsOf(heads, VaultSourceKind.VaultTransfer);
        var entryIds = SourceIdsOf(heads, VaultSourceKind.CurrentAccountEntry);

        // Split: a fiş's items, tenders and profit rows are three collections, and one joined query
        // would return their product.
        var documents =
            fisIds.Count == 0
                ? []
                : await context
                    .SaleDocuments.AsNoTracking()
                    .Include(d => d.Items)
                    .Include(d => d.Tenders)
                    .AsSplitQuery()
                    .Where(d => fisIds.Contains(d.Id))
                    .ToDictionaryAsync(d => d.Id, cancellationToken);

        var transfers =
            transferIds.Count == 0
                ? []
                : await context
                    .VaultTransfers.AsNoTracking()
                    .Where(t => transferIds.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, cancellationToken);

        var counterparties = entryIds.Count == 0 ? [] : await CounterpartiesAsync(entryIds, cancellationToken);

        var vaultNames = await context.VaultNamesAsync(
            [
                .. heads.Select(h => (int?)h.VaultId),
                .. documents.Values.SelectMany(SaleLegProjection.PlacesOf),
                // The other end of a transfer, from each block's own side: the same transfer is two
                // blocks on a page of several drawers, and each names the other's drawer.
                .. heads
                    .Where(h => h.SourceKind == VaultSourceKind.VaultTransfer)
                    .Select(h =>
                        transfers.TryGetValue(h.NumberedBy, out var t) ? (int?)Counterpart(t, h.VaultId) : null
                    ),
            ],
            cancellationToken
        );

        return new PageContent(
            documents,
            movements.ToLookup(m => m.VaultTransactionId),
            transfers,
            counterparties,
            vaultNames,
            // A purchase says what the tenant paid for its goods, and its screen is the owner's and the
            // stock officer's. A seller working the drawer still sees the grams arrive; the row just
            // leads nowhere for them.
            OpensStockPurchases: currentUser.CanManageStore
        );
    }

    /// <summary>The customer behind each cari entry — whose statement a collection opens.</summary>
    /// <remarks>
    /// An explicit two-step join: <c>CurrentAccountEntry</c> carries no navigation to its account, and
    /// the id this produces is the <i>customer's</i>, not the entry's. See
    /// <see cref="VaultTransactionLinkTarget"/>.
    /// </remarks>
    private Task<Dictionary<int, CounterpartyRef>> CounterpartiesAsync(
        List<int> entryIds,
        CancellationToken cancellationToken
    ) =>
        (
            from entry in context.CurrentAccountEntries.AsNoTracking()
            join account in context.CurrentAccounts.AsNoTracking() on entry.CurrentAccountId equals account.Id
            // Through the card rule: a payment to a workshop is still a line of the drawer it left,
            // but a seller is not handed the workshop's name or a link to its statement — see
            // CounterpartyAccess. The row then has no link, like any whose source has gone.
            join counterparty in context.Counterparties.AsNoTracking().VisibleTo(currentUser)
                on account.CounterpartyId equals counterparty.Id
            where entryIds.Contains(entry.Id)
            select new
            {
                EntryId = entry.Id,
                account.CounterpartyId,
                counterparty.FullName,
            }
        ).ToDictionaryAsync(x => x.EntryId, x => new CounterpartyRef(x.CounterpartyId, x.FullName), cancellationToken);

    private static List<int> SourceIdsOf(IEnumerable<TransactionHead> heads, VaultSourceKind kind) =>
        [.. heads.Where(h => h.SourceKind == kind).Select(h => h.NumberedBy).Distinct()];

    /// <summary>The drawer at the other end of a transfer, from the given drawer's side.</summary>
    private static int Counterpart(VaultTransfer transfer, int vaultId) =>
        transfer.SourceVaultId == vaultId ? transfer.TargetVaultId : transfer.SourceVaultId;

    private sealed record CounterpartyRef(int CounterpartyId, string FullName);

    /// <summary>One page's worth of loaded rows, and how each transaction is drawn from them.</summary>
    /// <param name="Movements">
    /// Each block's own drawer's movements, by header id. A fiş's are here too, for its balance alone: its
    /// legs are its document's.
    /// </param>
    private sealed record PageContent(
        IReadOnlyDictionary<int, SaleDocument> Documents,
        ILookup<int, VaultMovement> Movements,
        IReadOnlyDictionary<int, VaultTransfer> Transfers,
        IReadOnlyDictionary<int, CounterpartyRef> Counterparties,
        IReadOnlyDictionary<int, string> VaultNames,
        bool OpensStockPurchases
    )
    {
        public VaultTransactionDto Transaction(
            TransactionHead head,
            IReadOnlyList<VaultBalanceAfterDto> balancesAfter
        ) =>
            head.SourceKind == VaultSourceKind.SaleDocument
                ? FisBlock(head, balancesAfter)
                : MovementBlock(head, balancesAfter);

        // Every drawer on a page has its header, and a header cannot outlive its drawer (a drawer with a
        // ledger is closed, never deleted), so the name is always here; the empty string is only what a
        // test fixture without names reads.
        private string NameOf(TransactionHead head) => VaultNames.GetValueOrDefault(head.VaultId, string.Empty);

        /// <summary>A fiş, whole, as its document records it.</summary>
        /// <remarks>
        /// A fiş is never deleted, so its document is always there to read; a missing one is a broken
        /// ledger, and inventing a block for it would hide that rather than show it.
        /// </remarks>
        private VaultTransactionDto FisBlock(TransactionHead head, IReadOnlyList<VaultBalanceAfterDto> balancesAfter)
        {
            var document = Documents.TryGetValue(head.NumberedBy, out var found)
                ? found
                : throw new InvalidOperationException(
                    $"Fiş {head.NumberedBy} is on a drawer but its document is gone."
                );

            return new VaultTransactionDto(
                Id: head.Id,
                VaultId: head.VaultId,
                VaultName: NameOf(head),
                SourceKind: head.SourceKind,
                Number: TransactionNumber.For(head.SourceKind, head.NumberedBy, document.DocumentNo),
                OccurredAt: head.OccurredAt,
                IsCancelled: document.Status == SaleDocumentStatus.Cancelled,
                Kind: document.Kind,
                Profits: ProfitAmountDto.ListOf(document.Profits),
                IsProfitUncomputed: document.IsProfitUncomputed,
                Link: new VaultTransactionLinkDto(VaultTransactionLinkTarget.SaleDocument, document.Id, Label: null),
                Legs: SaleLegProjection.Of(document, VaultNames),
                BalancesAfter: balancesAfter
            );
        }

        /// <summary>A transfer, a cari entry or a hand-typed row: its movements on this drawer.</summary>
        private VaultTransactionDto MovementBlock(
            TransactionHead head,
            IReadOnlyList<VaultBalanceAfterDto> balancesAfter
        )
        {
            var transfer =
                head.SourceKind == VaultSourceKind.VaultTransfer ? Transfers.GetValueOrDefault(head.NumberedBy) : null;

            return new VaultTransactionDto(
                Id: head.Id,
                VaultId: head.VaultId,
                VaultName: NameOf(head),
                SourceKind: head.SourceKind,
                Number: TransactionNumber.For(head.SourceKind, head.NumberedBy, documentNo: null),
                OccurredAt: head.OccurredAt,
                // A hand-typed entry has no document to carry a status, so its own lines say it: the
                // undo is written into the same transaction. A stock purchase and a labelled piece are
                // read the same way — both are taken back whole, by reversals in their own block — so
                // the page needs no read of the purchase to say it was cancelled.
                IsCancelled: head.SourceKind
                    is VaultSourceKind.Manual
                        or VaultSourceKind.StockPurchase
                        or VaultSourceKind.Product
                    ? HandTypedEntries.IsCancelled(Movements[head.Id])
                    : transfer?.WasReturnedToSource ?? false,
                Kind: null,
                Profits: null,
                IsProfitUncomputed: null,
                Link: LinkFor(head, transfer),
                Legs: MovementLegProjection.Of(Movements[head.Id], VaultNames),
                BalancesAfter: balancesAfter
            );
        }

        /// <summary>Gives a transaction somewhere to go, when there is somewhere.</summary>
        /// <remarks>
        /// <para>A transfer names the drawer at the other end — it has no number a jeweler ever says out
        /// loud, and "Depo" answers where it went in one word. A cari entry opens the customer's
        /// statement. A hand-typed row has no document to open, and a count has no screen of its own.</para>
        ///
        /// <para>A source whose row has since gone gets nothing: the label is what the link is for, and
        /// inventing one would send the reader nowhere.</para>
        /// </remarks>
        private VaultTransactionLinkDto? LinkFor(TransactionHead head, VaultTransfer? transfer) =>
            head.SourceKind switch
            {
                VaultSourceKind.VaultTransfer
                    when transfer is not null
                        && VaultNames.TryGetValue(Counterpart(transfer, head.VaultId), out var name) => new(
                    VaultTransactionLinkTarget.VaultTransfer,
                    transfer.Id,
                    name
                ),
                VaultSourceKind.CurrentAccountEntry
                    when Counterparties.TryGetValue(head.NumberedBy, out var counterparty) => new(
                    VaultTransactionLinkTarget.CounterpartyStatement,
                    counterparty.CounterpartyId,
                    counterparty.FullName
                ),
                // No label: the row's own number is the purchase's, as a fiş's is.
                VaultSourceKind.StockPurchase when OpensStockPurchases => new(
                    VaultTransactionLinkTarget.StockPurchase,
                    head.NumberedBy,
                    Label: null
                ),
                _ => null,
            };
    }
}
