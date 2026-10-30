using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.GetBalances;

/// <summary>
/// The tenant-wide "who owes me" list, with each debt aged.
/// </summary>
/// <param name="AgedUnit">
/// Which register the ageing columns describe. One unit at a time because grams and lira share no
/// scale; the balance chips still show every open register.
/// </param>
/// <remarks>
/// A balance alone cannot say who to call: two customers owing 50,000 are not the same customer if
/// one bought yesterday and the other stopped paying in March.
/// </remarks>
public sealed record GetCurrentAccountBalancesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<CounterpartyBalanceRowDto>>,
        ITenantScoped,
        IBalanceFilter
{
    /// <remarks>
    /// Nullable, with the default applied in the handler rather than as a property initialiser:
    /// minimal API binding treats a non-nullable value type on an <c>[AsParameters]</c> query as
    /// required and rejects the request with a 400 before any initialiser is read.
    /// </remarks>
    public SettlementUnit? AgedUnit { get; init; }

    /// <summary>
    /// Unset means the whole book — every account, whatever it owes. Narrowing to debtors is the
    /// screen's usual errand but not its only one: a tenant reconciling asks who is in credit, and a
    /// default that hid them made an empty table look like missing data.
    /// </summary>
    /// <inheritdoc cref="AgedUnit" path="/remarks"/>
    public CounterpartyBalanceFilter? BalanceState { get; init; }

    /// <summary>
    /// Customers, wholesalers or workshops — "atölyelere borcum" is this list narrowed to workshops.
    /// Unset means every card the caller may see.
    /// </summary>
    /// <inheritdoc cref="AgedUnit" path="/remarks"/>
    public CounterpartyRole? Role { get; init; }

    // SearchTerm comes from QueryParamsBase and satisfies IBalanceFilter as it stands.
}

internal sealed class GetCurrentAccountBalancesQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetCurrentAccountBalancesQuery, PaginatedList<CounterpartyBalanceRowDto>>
{
    public async Task<Result<PaginatedList<CounterpartyBalanceRowDto>>> Handle(
        GetCurrentAccountBalancesQuery request,
        CancellationToken cancellationToken
    )
    {
        var agedUnit = request.AgedUnit ?? SettlementUnit.TRY;

        // The one filter the totals above the table apply too — the card rule included.
        var query = context.CurrentAccounts.ApplyBalanceFilters(request, context.Counterparties, currentUser);

        var page = await CallList(query, agedUnit)
            .AsNoTracking()
            .Select(a => new
            {
                AccountId = a.Id,
                a.CounterpartyId,
                CounterpartyFullName = a.Counterparty!.FullName,
                a.Counterparty.Role,
                a.Counterparty.PhoneNumber,
                a.CreditLimit,
                a.CreditLimitUnit,
                Balances = a
                    .Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                LastMovementAt = a.Entries.Max(e => (DateTimeOffset?)e.OccurredAt),
            })
            .PageByAsync(request, cancellationToken);

        // Only for the page in hand. Ageing needs every movement behind a balance, and a tenant-wide
        // fetch would drag years of ledger through memory to draw fifty rows. Skipped outright on an
        // empty page — a search that matched nobody, or a debtor filter on a tenant with none, which is
        // the commonest empty state this screen has: there is nothing to age, and the query would be
        // a round trip for a predicate that can never match.
        var accountIds = page.Items.Select(r => r.AccountId).ToList();
        var today = timeProvider.GetUtcToday();

        Dictionary<int, AgingBuckets> agingByAccount =
            accountIds.Count == 0 ? [] : await AgeByAccountAsync(accountIds, agedUnit, today, cancellationToken);

        return Result.Success(
            page.Map(r =>
            {
                var aging = agingByAccount.GetValueOrDefault(r.AccountId);

                // Checked in the limit's own register: a lira cap says nothing about a gold debt.
                var limitUnit = r.CreditLimitUnit ?? agedUnit;
                var balanceInLimitUnit = r.Balances.FirstOrDefault(b => b.Unit == limitUnit)?.Balance ?? 0m;

                return new CounterpartyBalanceRowDto(
                    r.CounterpartyId,
                    r.CounterpartyFullName,
                    r.Role,
                    r.PhoneNumber,
                    r.Balances,
                    agedUnit,
                    new AgingBucketsDto(aging.UpTo30, aging.Days31To60, aging.Days61To90, aging.Over90),
                    r.CreditLimit,
                    r.CreditLimitUnit,
                    // A flag, not a block: the jeweler at the counter knows things the limit does not.
                    CurrentAccount.Exceeds(r.CreditLimit, r.CreditLimitUnit, limitUnit, balanceInLimitUnit),
                    r.LastMovementAt
                );
            })
        );
    }

    /// <summary>The accounts in the order the screen reads them: the biggest debt in the aged register first.</summary>
    /// <remarks>
    /// This screen is a call list, and a call list sorted by name buries the customer worth phoning. The name
    /// orders those who owe the same, and the id ends the sort: two cards can share a name and a balance —
    /// nought, above all — and a page boundary must not hand one of them out twice. <c>internal</c> so the
    /// emitted ORDER BY can be read.
    /// </remarks>
    internal static IQueryable<CurrentAccount> CallList(IQueryable<CurrentAccount> accounts, SettlementUnit agedUnit) =>
        accounts
            .OrderByDescending(a => a.Balances.Where(b => b.Unit == agedUnit).Select(b => b.Balance).FirstOrDefault())
            .ThenBy(a => a.Counterparty!.FullName)
            .ThenBy(a => a.Id);

    /// <summary>Every movement behind the page's balances, bucketed by age, one account at a time.</summary>
    private async Task<Dictionary<int, AgingBuckets>> AgeByAccountAsync(
        List<int> accountIds,
        SettlementUnit agedUnit,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var movements = await context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => accountIds.Contains(e.CurrentAccountId) && e.Unit == agedUnit)
            .Select(e => new
            {
                e.CurrentAccountId,
                e.OccurredAt,
                e.Amount,
            })
            .ToListAsync(cancellationToken);

        return movements
            .GroupBy(m => m.CurrentAccountId)
            .ToDictionary(
                g => g.Key,
                g =>
                    CurrentAccountAging.Age(
                        g.Select(m => new LedgerMovement(DateOnly.FromDateTime(m.OccurredAt.UtcDateTime), m.Amount)),
                        today
                    )
            );
    }
}
