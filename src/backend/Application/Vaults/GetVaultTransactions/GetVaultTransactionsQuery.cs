using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultTransactions;

/// <summary>
/// One drawer's history, a transaction at a time — Kasa Hareketleri.
/// </summary>
/// <remarks>
/// <para>Every fiş, transfer, cari entry and hand-typed movement that touched the drawer, each as one
/// block with all its legs and — for a reader who may know — what the fiş earned. Paged, filtered and
/// sorted by transaction, so a block is never split and never shown with a leg missing; see
/// <see cref="TransactionKeys"/>.</para>
///
/// <para>Open to every tenant role; which drawer a store-bound reader may open is settled in the
/// handler, from the drawer's assignments.</para>
/// </remarks>
public sealed record GetVaultTransactionsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<VaultTransactionDto>>,
        ITenantScoped
{
    /// <summary>The default order: the latest transaction first.</summary>
    public const string NewestFirst = "occurredAt desc";

    /// <summary>The one other order a drawer's history can be read in.</summary>
    public const string OldestFirst = "occurredAt asc";

    public int VaultId { get; init; }

    /// <summary>
    /// Selects the transactions with at least one movement of this type — a cancelled fiş, say, by its
    /// reversal — and returns each of them whole.
    /// </summary>
    /// <remarks>
    /// Nullable because minimal-API binding makes a non-nullable value type on an
    /// <c>[AsParameters]</c> record <i>required</i> — the request is rejected before any initialiser runs.
    /// </remarks>
    public VaultMovementType? MovementType { get; init; }

    /// <summary>The first day a matching movement may fall on.</summary>
    /// <remarks>
    /// A transaction found by a movement inside the range keeps its own time: a fiş cancelled today and
    /// found by today's date is still listed at the day it was rung up.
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

    /// <summary>A filter on what moved — its type or its valuable — which a fiş that moved nothing here cannot match.</summary>
    internal bool NarrowsByWhatMoved => MovementType is not null || AssetKind is not null;

    /// <summary>Any filter a movement has to match for its transaction to be listed.</summary>
    internal bool NarrowsMovements => NarrowsByWhatMoved || From is not null || To is not null;

    internal bool IsOldestFirst => string.Equals(OrderBy?.Trim(), OldestFirst, StringComparison.OrdinalIgnoreCase);
}

internal sealed class GetVaultTransactionsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultTransactionsQuery, PaginatedList<VaultTransactionDto>>
{
    public async Task<Result<PaginatedList<VaultTransactionDto>>> Handle(
        GetVaultTransactionsQuery request,
        CancellationToken cancellationToken
    )
    {
        var readable = await VaultAccess.EnsureReadableAsync(context, currentUser, request.VaultId, cancellationToken);

        if (readable.IsFailure)
            return Result.Failure<PaginatedList<VaultTransactionDto>>(readable.Error);

        var page = await TransactionKeys
            .For(context, request)
            .Ordered(request.IsOldestFirst)
            .PageByAsync(request, cancellationToken);

        if (page.Items.Count == 0)
            return Result.Success(new PaginatedList<VaultTransactionDto>([], page.TotalCount, page.PageNumber, page.PageSize));

        var content = await LoadAsync(request.VaultId, page.Items, cancellationToken);

        // Built in full and then gated: what a seller may read is EarningsConfidentiality's decision,
        // never a ternary here.
        return Result.Success(
            page.Map(key =>
                EarningsConfidentiality.Redact(content.Transaction(request.VaultId, key), currentUser.CanSeeEarnings)
            )
        );
    }

    /// <summary>Everything the page's transactions are drawn from, in a fixed number of reads.</summary>
    /// <remarks>
    /// <para><b>Per kind, never per transaction.</b> The fişler with their lines, this drawer's movements
    /// for the rest, the transfers and cari entries behind them, and one read for every vault name any
    /// of it mentions — each skipped when the page holds none of that kind.</para>
    ///
    /// <para><b>A fiş comes from its document, whole.</b> Its movements here are not read at all: the
    /// document says what crossed the counter wherever it landed, and a reversal is the fiş's status,
    /// not a leg.</para>
    ///
    /// <para><b>Everything else by its source id, whatever its kind.</b> The movement read names no
    /// source kind but the fiş, so a kind added tomorrow still arrives with its legs rather than as an
    /// empty block. Two kinds sharing an id in the same drawer both come back, and the lookup keeps
    /// each movement under its own key — at most a page's worth of extra rows.</para>
    /// </remarks>
    private async Task<PageContent> LoadAsync(
        int vaultId,
        IReadOnlyCollection<TransactionKey> keys,
        CancellationToken cancellationToken
    )
    {
        var fisIds = IdsOf(keys, k => k.Kind == VaultSourceKind.SaleDocument);
        var sourcedIds = IdsOf(keys, k => k.Kind is not (VaultSourceKind.SaleDocument or VaultSourceKind.Manual));
        var handTypedIds = IdsOf(keys, k => k.Kind == VaultSourceKind.Manual);
        var transferIds = IdsOf(keys, k => k.Kind == VaultSourceKind.VaultTransfer);
        var entryIds = IdsOf(keys, k => k.Kind == VaultSourceKind.CurrentAccountEntry);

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

        var movements =
            sourcedIds.Count + handTypedIds.Count == 0
                ? []
                : await context
                    .VaultMovements.AsNoTracking()
                    .Where(m => m.VaultId == vaultId)
                    .Where(m =>
                        (
                            m.SourceId != null
                            && m.SourceKind != VaultSourceKind.SaleDocument
                            && sourcedIds.Contains(m.SourceId.Value)
                        ) || (m.SourceId == null && handTypedIds.Contains(m.Id))
                    )
                    .ToListAsync(cancellationToken);

        var transfers =
            transferIds.Count == 0
                ? []
                : await context
                    .VaultTransfers.AsNoTracking()
                    .Where(t => transferIds.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, cancellationToken);

        var customers = entryIds.Count == 0 ? [] : await CustomersAsync(entryIds, cancellationToken);

        var vaultNames = await context.VaultNamesAsync(
            [
                vaultId,
                .. documents.Values.SelectMany(SaleLegProjection.PlacesOf),
                .. transfers.Values.Select(t => (int?)Counterpart(t, vaultId)),
            ],
            cancellationToken
        );

        return new PageContent(
            documents,
            movements.ToLookup(TransactionKey.Of),
            transfers,
            customers,
            vaultNames
        );
    }

    /// <summary>The customer behind each cari entry — whose statement a collection opens.</summary>
    /// <remarks>
    /// An explicit two-step join: <c>CurrentAccountEntry</c> carries no navigation to its account, and
    /// the id this produces is the <i>customer's</i>, not the entry's. See
    /// <see cref="VaultTransactionLinkTarget"/>.
    /// </remarks>
    private Task<Dictionary<int, CustomerRef>> CustomersAsync(List<int> entryIds, CancellationToken cancellationToken) =>
        (
            from entry in context.CurrentAccountEntries.AsNoTracking()
            join account in context.CurrentAccounts.AsNoTracking() on entry.CurrentAccountId equals account.Id
            join customer in context.Customers.AsNoTracking() on account.CustomerId equals customer.Id
            where entryIds.Contains(entry.Id)
            select new
            {
                EntryId = entry.Id,
                account.CustomerId,
                customer.FullName,
            }
        ).ToDictionaryAsync(x => x.EntryId, x => new CustomerRef(x.CustomerId, x.FullName), cancellationToken);

    private static List<int> IdsOf(IEnumerable<TransactionKey> keys, Func<TransactionKey, bool> belongs) =>
        [.. keys.Where(belongs).Select(k => k.Id).Distinct()];

    /// <summary>The drawer at the other end of a transfer, from this drawer's side.</summary>
    private static int Counterpart(VaultTransfer transfer, int vaultId) =>
        transfer.SourceVaultId == vaultId ? transfer.TargetVaultId : transfer.SourceVaultId;

    private sealed record CustomerRef(int CustomerId, string FullName);

    /// <summary>One page's worth of loaded rows, and how each transaction is drawn from them.</summary>
    private sealed record PageContent(
        IReadOnlyDictionary<int, SaleDocument> Documents,
        ILookup<(VaultSourceKind Kind, int Id), VaultMovement> Movements,
        IReadOnlyDictionary<int, VaultTransfer> Transfers,
        IReadOnlyDictionary<int, CustomerRef> Customers,
        IReadOnlyDictionary<int, string> VaultNames
    )
    {
        public VaultTransactionDto Transaction(int vaultId, TransactionKey key) =>
            key.Kind == VaultSourceKind.SaleDocument ? FisBlock(key) : MovementBlock(vaultId, key);

        /// <summary>A fiş, whole, as its document records it.</summary>
        /// <remarks>
        /// A fiş is never deleted, so its document is always there to read; a missing one is a broken
        /// ledger, and inventing a block for it would hide that rather than show it.
        /// </remarks>
        private VaultTransactionDto FisBlock(TransactionKey key)
        {
            var document = Documents.TryGetValue(key.Id, out var found)
                ? found
                : throw new InvalidOperationException($"Fiş {key.Id} moved a drawer but its document is gone.");

            return new VaultTransactionDto(
                Id: IdOf(key),
                SourceKind: key.Kind,
                SourceId: key.Id,
                Number: TransactionNumber.For(key.Kind, key.Id, document.DocumentNo),
                OccurredAt: key.OccurredAt,
                IsCancelled: document.Status == SaleDocumentStatus.Cancelled,
                Kind: document.Kind,
                Profits: ProfitAmountDto.ListOf(document.Profits),
                IsProfitUncomputed: document.IsProfitUncomputed,
                Link: new VaultTransactionLinkDto(VaultTransactionLinkTarget.SaleDocument, document.Id, document.DocumentNo),
                Legs: SaleLegProjection.Of(document, VaultNames)
            );
        }

        /// <summary>A transfer, a cari entry or a hand-typed row: this drawer's own movements.</summary>
        private VaultTransactionDto MovementBlock(int vaultId, TransactionKey key)
        {
            var transfer = key.Kind == VaultSourceKind.VaultTransfer ? Transfers.GetValueOrDefault(key.Id) : null;

            return new VaultTransactionDto(
                Id: IdOf(key),
                SourceKind: key.Kind,
                SourceId: key.Kind == VaultSourceKind.Manual ? null : key.Id,
                Number: TransactionNumber.For(key.Kind, key.Id, documentNo: null),
                OccurredAt: key.OccurredAt,
                IsCancelled: transfer?.WasReturnedToSource ?? false,
                Kind: null,
                Profits: null,
                IsProfitUncomputed: null,
                Link: LinkFor(vaultId, key, transfer),
                Legs: MovementLegProjection.Of(Movements[(key.Kind, key.Id)], VaultNames)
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
        private VaultTransactionLinkDto? LinkFor(int vaultId, TransactionKey key, VaultTransfer? transfer) =>
            key.Kind switch
            {
                VaultSourceKind.VaultTransfer
                    when transfer is not null && VaultNames.TryGetValue(Counterpart(transfer, vaultId), out var name) =>
                    new(VaultTransactionLinkTarget.VaultTransfer, transfer.Id, name),
                VaultSourceKind.CurrentAccountEntry when Customers.TryGetValue(key.Id, out var customer) => new(
                    VaultTransactionLinkTarget.CustomerStatement,
                    customer.CustomerId,
                    customer.FullName
                ),
                _ => null,
            };

        private static string IdOf(TransactionKey key) => $"{key.Kind}:{key.Id}";
    }
}
