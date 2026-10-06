using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>
/// Loads one account statement. Shared by the screen and the spreadsheet, because they must be the
/// same page — a customer who exports the ekstre and compares it against the tab is checking the
/// shop's arithmetic, and two code paths would eventually give them two answers.
/// </summary>
internal static class StatementLoader
{
    /// <param name="user">
    /// Who is reading. A supplier's statement lists what each delivery owed, so it is loaded through
    /// the card rule and reads as not found to a seller — see <see cref="CustomerAccess"/>.
    /// </param>
    public static async Task<Result<LoadedStatement>> LoadAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int customerId,
        SettlementUnit unit,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken
    )
    {
        var customer = await context
            .Customers.AsNoTracking()
            .VisibleTo(user)
            .Where(c => c.Id == customerId)
            .Select(c => new { c.FullName, AccountId = (int?)c.CurrentAccount!.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
            return Result.Failure<LoadedStatement>(CustomerErrors.NotFound(customerId));

        if (customer.AccountId is null)
            return Result.Failure<LoadedStatement>(CurrentAccountErrors.NotFound(customerId));

        var ledger = context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == customer.AccountId && e.Unit == unit);

        // Summed in SQL, not walked: a customer of ten years has thousands of entries and none of them
        // belong on this page — only the one number they add up to.
        var openingBalance = await ledger.Where(e => e.OccurredAt < from).SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;

        // Exclusive upper bound over a full day: the client sends midnight, and a movement posted at
        // 14:00 on the last day of the range belongs on the page.
        // Projected, not materialised as entities: the statement reads five columns and the page
        // prints five columns. See StatementEntry.
        var entries = await ledger
            .Where(e => e.OccurredAt >= from && e.OccurredAt < to.AddDays(1))
            .Select(e => new StatementEntry(e.OccurredAt, e.EntryType, e.Description, e.ActorFullName, e.Amount))
            .ToListAsync(cancellationToken);

        return Result.Success(new LoadedStatement(customer.FullName, StatementBuilder.Build(unit, openingBalance, entries)));
    }
}

internal sealed record LoadedStatement(string CustomerFullName, Statement Statement);
