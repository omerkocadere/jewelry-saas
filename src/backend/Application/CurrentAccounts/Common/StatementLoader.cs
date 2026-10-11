using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>
/// Loads one account statement — the ekstre a customer is handed as a spreadsheet, read over the same
/// period the card's ledger tab is showing.
/// </summary>
/// <remarks>
/// <b>Either end of the period may be left open, and an open end is the books' own.</b> The tab's two
/// date boxes are optional, and the statement is that tab as a file: no start is the first movement the
/// account ever had, no end is the last. Neither is a date — a caller made to send one invents it, and
/// an invented start is printed on the customer's paper as the day their balance was carried over from.
/// </remarks>
internal static class StatementLoader
{
    /// <param name="user">
    /// Who is reading. A supplier's statement lists what each delivery owed, so it is loaded through
    /// the card rule and reads as not found to a seller — see <see cref="CounterpartyAccess"/>.
    /// </param>
    /// <param name="from">The first day on the page. Null for a statement from the account's first movement.</param>
    /// <param name="to">The last day on the page, inclusive. Null for a statement up to its last movement.</param>
    public static async Task<Result<LoadedStatement>> LoadAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int counterpartyId,
        SettlementUnit unit,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken
    )
    {
        var counterparty = await context
            .Counterparties.AsNoTracking()
            .VisibleTo(user)
            .Where(c => c.Id == counterpartyId)
            .Select(c => new { c.FullName, AccountId = (int?)c.CurrentAccount!.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (counterparty is null)
            return Result.Failure<LoadedStatement>(CounterpartyErrors.NotFound(counterpartyId));

        if (counterparty.AccountId is null)
            return Result.Failure<LoadedStatement>(CurrentAccountErrors.NotFound(counterpartyId));

        var ledger = context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == counterparty.AccountId && e.Unit == unit);

        // Summed in SQL, not walked: a customer of ten years has thousands of entries and none of them
        // belong on this page — only the one number they add up to. With no start there is nothing
        // before the page to add up: the account opened at zero, and that is not asked of the database.
        var openingBalance = from is { } start
            ? await ledger.Where(e => e.OccurredAt < start).SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m
            : 0m;

        // Exclusive upper bound over a full day: the client sends midnight, and a movement posted at
        // 14:00 on the last day of the range belongs on the page.
        var toExclusive = to?.EndOfDayExclusive();

        // Projected, not materialised as entities: the statement reads five columns and the page
        // prints five columns. See StatementEntry.
        //
        // Ordered here, in posting order, because SQL Server returns rows in no order without an ORDER BY:
        // the builder's stable sort by OccurredAt keeps the order rows arrive in, and two entries of one
        // instant — a sale and the collection taken against it — must read the way the ledger tab reads
        // them, (OccurredAt, Id), or the running balance between them disagrees.
        var entries = await ledger
            .WhereIf(from, e => e.OccurredAt >= from!.Value)
            .WhereIf(toExclusive, e => e.OccurredAt < toExclusive!.Value)
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Select(e => new StatementEntry(e.OccurredAt, e.EntryType, e.Description, e.ActorFullName, e.Amount))
            .ToListAsync(cancellationToken);

        return Result.Success(
            new LoadedStatement(counterparty.FullName, StatementBuilder.Build(unit, openingBalance, entries))
        );
    }
}

internal sealed record LoadedStatement(string CounterpartyFullName, Statement Statement);
