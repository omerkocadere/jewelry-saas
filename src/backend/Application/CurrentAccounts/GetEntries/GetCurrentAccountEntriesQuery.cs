using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Domain.Valuables;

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
        // A supplier's ledger is what the shop paid for its goods; to a seller the account is not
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
        var fisIds = page.Items.Where(e => e.SourceKind == CurrentAccountSourceKind.SaleDocument && e.SourceId is not null)
            .Select(e => e.SourceId!.Value)
            .Distinct()
            .ToList();
        var documentNos = await context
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
    /// The balance after each movement of the page — see <see cref="RunningBalances"/>. One sum per unit on
    /// the page: everything up to that unit's newest movement here, in the order the ledger is listed
    /// (when it happened, then its id). The period filter does not narrow it: a balance is where the
    /// account stood, not where the shown period leaves it.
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
            seeds[newest.Unit] = await context
                .CurrentAccountEntries.AsNoTracking()
                .Where(e => e.CurrentAccountId == accountId && e.Unit == newest.Unit)
                .Where(e =>
                    e.OccurredAt < newest.OccurredAt
                    || (e.OccurredAt == newest.OccurredAt && e.Id <= newest.Id)
                )
                .SumAsync(e => e.Amount, cancellationToken);
        }

        var after = RunningBalances.After([.. items.Select(e => (e.Unit, e.Amount))], seeds);

        return items.Select((e, i) => (e.Id, Balance: after[i])).ToDictionary(x => x.Id, x => x.Balance);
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
