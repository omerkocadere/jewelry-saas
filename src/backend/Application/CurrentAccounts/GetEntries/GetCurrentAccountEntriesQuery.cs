using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CurrentAccounts.GetEntries;

/// <summary>One customer's ledger, newest first — the "Cari Hareketler" tab.</summary>
public sealed record GetCurrentAccountEntriesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<CurrentAccountEntryDto>>,
        ITenantScoped
{
    public int CounterpartyId { get; init; }

    /// <summary>Left null the tab shows every register at once, which is how a card is usually read.</summary>
    public SettlementUnit? Unit { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }
}

internal sealed class GetCurrentAccountEntriesQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    SaleInvoiceBadges invoiceBadges
) : IQueryHandler<GetCurrentAccountEntriesQuery, PaginatedList<CurrentAccountEntryDto>>
{
    public async Task<Result<PaginatedList<CurrentAccountEntryDto>>> Handle(
        GetCurrentAccountEntriesQuery request,
        CancellationToken cancellationToken
    )
    {
        // A supplier's ledger is what the tenant paid for its goods; to a seller the account is not
        // there — see CounterpartyAccess.
        var accountId = await context
            .CurrentAccounts.VisibleTo(currentUser)
            .Where(a => a.CounterpartyId == request.CounterpartyId)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (accountId is null)
            return Result.Failure<PaginatedList<CurrentAccountEntryDto>>(
                CurrentAccountErrors.NotFound(request.CounterpartyId)
            );

        var toExclusive = request.To?.EndOfDayExclusive();

        var page = await context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == accountId)
            .WhereIf(request.Unit, e => e.Unit == request.Unit!.Value)
            .WhereIf(request.From, e => e.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, e => e.OccurredAt < toExclusive!.Value)
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Select(e => new CurrentAccountEntryDto(
                e.Id,
                string.Empty,
                e.OccurredAt,
                e.Unit,
                e.Amount,
                0m,
                e.EntryType,
                e.SourceKind,
                e.SourceId,
                e.Description,
                e.ActorFullName,
                e.VaultId,
                null,
                null
            ))
            .PageByAsync(request, cancellationToken);

        // A fiş is numbered by the number printed on it, which lives on the document, not the entry.
        var fisIds = page
            .Items.Where(e => e.SourceKind == CurrentAccountSourceKind.SaleDocument && e.SourceId is not null)
            .Select(e => e.SourceId!.Value)
            .Distinct()
            .ToList();

        // A page with no fiş on it — a supplier's ledger is every page of it — asks nothing.
        var documentNos =
            fisIds.Count == 0
                ? []
                : await context
                    .SaleDocuments.AsNoTracking()
                    .Where(d => fisIds.Contains(d.Id))
                    .Select(d => new { d.Id, d.DocumentNo })
                    .ToDictionaryAsync(d => d.Id, d => d.DocumentNo, cancellationToken);

        var balances = await BalancesAfterAsync(accountId.Value, page.Items, cancellationToken);

        // Named in a second read rather than joined: VaultNames reads closed and deleted vaults too, and
        // an entry whose drawer has since gone must still say where its money went.
        var names = await context.VaultNamesAsync(page.Items.Select(e => e.VaultId), cancellationToken);

        // The invoice rides on the entry the fiş itself left — its veresiye — and on no other: the correction a
        // cancellation writes beside it carries the same fiş, and is not a sale.
        var invoices = await invoiceBadges.ForSalesAsync(
            [.. page.Items.Where(IsAFissOwnEntry).Select(e => e.SourceId!.Value).Distinct()],
            cancellationToken
        );

        return Result.Success(
            page.Map(e =>
                e with
                {
                    Number = NumberOf(e, documentNos),
                    BalanceAfter = balances[e.Id],
                    VaultName = e.VaultId is { } id ? names.GetValueOrDefault(id) : null,
                    Invoice = IsAFissOwnEntry(e) ? invoices.GetValueOrDefault(e.SourceId!.Value) : null,
                }
            )
        );
    }

    /// <summary>
    /// The balance after each movement of the page — see <see cref="RunningBalances"/>. One read per unit on
    /// the page, for where the account stood after that unit's newest movement here
    /// (<see cref="BalanceAfter"/>); the rows under it follow by subtraction. The period filter does not
    /// narrow it: a balance is where the account stood, not where the shown period leaves it.
    /// </summary>
    private async Task<Dictionary<int, decimal>> BalancesAfterAsync(
        int accountId,
        IReadOnlyCollection<CurrentAccountEntryDto> items,
        CancellationToken cancellationToken
    )
    {
        var seeds = new Dictionary<SettlementUnit, decimal>();

        foreach (var newest in items.GroupBy(e => e.Unit).Select(g => g.First()))
        {
            // Single: an entry's first posting opened its register's balance row (LedgerPosting), and the
            // row is one per account and unit.
            seeds[newest.Unit] = await BalanceAfter(context, accountId, newest.Unit, newest.OccurredAt, newest.Id)
                .SingleAsync(cancellationToken);
        }

        var after = RunningBalances.After([.. items.Select(e => (e.Unit, e.Amount))], seeds);

        return items.Select((e, i) => (e.Id, Balance: after[i])).ToDictionary(x => x.Id, x => x.Balance);
    }

    /// <summary>
    /// Where one register of the account stood right after a movement: what it holds now, less everything
    /// written after that movement.
    /// </summary>
    /// <remarks>
    /// <para><b>Counted back from the balance, never forward from the first entry</b> — the drawer history's
    /// rule (<c>VaultBalancesAfter</c>), for its reason. <c>CurrentAccountBalance</c> already holds what the
    /// entries sum to, entry by entry at the ledger's own precision, so the first page of a customer of ten
    /// years reads that row and no entry at all; summed forward it read every one of them, each time the
    /// tab was opened.</para>
    ///
    /// <para><b>In the order the ledger is read</b>: when it happened, then the order it was written in. An
    /// entry typed today for last week is "after" only the movements dated before it.</para>
    ///
    /// <para>Composed, not awaited, so its SQL can be read without a server.</para>
    /// </remarks>
    internal static IQueryable<decimal> BalanceAfter(
        IApplicationDbContext context,
        int accountId,
        SettlementUnit unit,
        DateTimeOffset occurredAt,
        int entryId
    )
    {
        var writtenSince = context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == accountId && e.Unit == unit)
            .Where(e => e.OccurredAt > occurredAt || (e.OccurredAt == occurredAt && e.Id > entryId));

        return context
            .CurrentAccountBalances.AsNoTracking()
            .Where(b => b.CurrentAccountId == accountId && b.Unit == unit)
            .Select(b => b.Balance - writtenSince.Sum(later => later.Amount));
    }

    /// <summary>The number the drawer screen prints for this movement — see <see cref="CurrentAccountEntryDto.Number"/>.</summary>
    private static string NumberOf(CurrentAccountEntryDto e, Dictionary<int, string> documentNos) =>
        e switch
        {
            { SourceKind: CurrentAccountSourceKind.SaleDocument, SourceId: { } id }
                when documentNos.TryGetValue(id, out var documentNo) => documentNo,
            { SourceKind: CurrentAccountSourceKind.StockPurchase, SourceId: { } id } => StockPurchase.NumberOf(id),
            _ => TransactionNumber.For(VaultSourceKind.CurrentAccountEntry, e.Id, documentNo: null),
        };

    private static bool IsAFissOwnEntry(CurrentAccountEntryDto entry) =>
        entry is { SourceKind: CurrentAccountSourceKind.SaleDocument, SourceId: not null }
        && entry.EntryType != CurrentAccountEntryType.Adjustment;
}
