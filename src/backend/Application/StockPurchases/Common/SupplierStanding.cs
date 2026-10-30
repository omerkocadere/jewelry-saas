using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;

namespace KuyumSmart.Application.StockPurchases.Common;

/// <summary>
/// Where a supplier's account stands <i>now</i>, read beside a purchase.
/// </summary>
/// <remarks>
/// <para><b>Beside the purchase, never derived from it.</b> The ledger is balance-forward: a payment
/// lands on the account and is matched to no purchase, so "this one is paid" is not a fact it holds.
/// What a purchase owes (<see cref="StockPurchaseDebtDto"/>) is what the document created, and it
/// stays that after every payment; what the supplier is owed today is the account's, and is read from
/// it. A list that printed the first under a "debt" heading told a tenant that had paid in full that it
/// still owed.</para>
///
/// <para><b>Every open balance, each in its own unit</b>, the way the account itself keeps them — a
/// gram debt is not closed by lira. Settled units are left out, so an empty list is a supplier the
/// tenant owes nothing and is owed nothing by.</para>
///
/// <para>The card rule applies like everywhere an account is reached through another road
/// (<see cref="CounterpartyAccess"/>).</para>
/// </remarks>
internal static class SupplierStanding
{
    /// <returns>The open balances of each card that has any; a card with none is absent.</returns>
    public static async Task<Dictionary<int, IReadOnlyList<CurrentAccountBalanceDto>>> SupplierStandingsAsync(
        this IApplicationDbContext context,
        ICurrentUser user,
        IEnumerable<int> counterpartyIds,
        CancellationToken cancellationToken
    )
    {
        var ids = counterpartyIds.Distinct().ToList();

        if (ids.Count == 0)
            return [];

        var rows = await context
            .CurrentAccounts.AsNoTracking()
            .VisibleTo(user)
            .Where(account => ids.Contains(account.CounterpartyId))
            .SelectMany(
                account => account.Balances.Where(balance => balance.Balance != 0),
                (account, balance) =>
                    new
                    {
                        account.CounterpartyId,
                        balance.Unit,
                        balance.Balance,
                    }
            )
            .OrderBy(row => row.Unit)
            .ToListAsync(cancellationToken);

        return rows.GroupBy(row => row.CounterpartyId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<CurrentAccountBalanceDto>)
                        [.. group.Select(row => new CurrentAccountBalanceDto(row.Unit, row.Balance))]
            );
    }
}
