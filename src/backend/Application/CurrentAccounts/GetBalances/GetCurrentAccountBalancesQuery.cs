using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Customers.Common;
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
        IQuery<PaginatedList<CustomerBalanceRowDto>>,
        ITenantScoped
{
    /// <remarks>
    /// Nullable, with the default applied in the handler rather than as a property initialiser:
    /// minimal API binding treats a non-nullable value type on an <c>[AsParameters]</c> query as
    /// required and rejects the request with a 400 before any initialiser is read.
    /// </remarks>
    public SettlementUnit? AgedUnit { get; init; }

    /// <summary>
    /// Unset means the whole book — every account, whatever it owes. Narrowing to debtors is the
    /// screen's usual errand but not its only one: a shop reconciling asks who is in credit, and a
    /// default that hid them made an empty table look like missing data.
    /// </summary>
    /// <inheritdoc cref="AgedUnit" path="/remarks"/>
    public CustomerBalanceFilter? BalanceState { get; init; }
}

internal sealed class GetCurrentAccountBalancesQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IQueryHandler<GetCurrentAccountBalancesQuery, PaginatedList<CustomerBalanceRowDto>>
{
    public async Task<Result<PaginatedList<CustomerBalanceRowDto>>> Handle(
        GetCurrentAccountBalancesQuery request,
        CancellationToken cancellationToken
    )
    {
        var term = request.SearchTerm?.Trim();
        var agedUnit = request.AgedUnit ?? SettlementUnit.TRY;
        var balanceState = request.BalanceState;

        var query = context
            .CurrentAccounts.WhereIf(term, a => a.Customer!.FullName.Contains(term!))
            .WhereIf(balanceState == CustomerBalanceFilter.Debtor, a => a.Balances.Any(b => b.Balance > 0))
            .WhereIf(
                balanceState == CustomerBalanceFilter.Creditor,
                a => a.Balances.Any(b => b.Balance < 0) && !a.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(
                balanceState == CustomerBalanceFilter.Settled,
                a => !a.Balances.Any(b => b.Balance != 0)
            );

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            // Biggest debt in the aged register first: this screen is a call list, and a call list
            // sorted by name buries the customer worth phoning.
            .OrderByDescending(a =>
                a.Balances.Where(b => b.Unit == agedUnit).Select(b => b.Balance).FirstOrDefault()
            )
            .ThenBy(a => a.Customer!.FullName)
            .Skip((request.PageNumberValue - 1) * request.PageSizeValue)
            .Take(request.PageSizeValue)
            .AsNoTracking()
            .Select(a => new
            {
                AccountId = a.Id,
                a.CustomerId,
                CustomerFullName = a.Customer!.FullName,
                a.Customer.PhoneNumber,
                a.CreditLimit,
                a.CreditLimitUnit,
                Balances = a
                    .Balances.Where(b => b.Balance != 0)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                LastMovementAt = a.Entries.Max(e => (DateTimeOffset?)e.OccurredAt),
            })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return Result.Success(
                new PaginatedList<CustomerBalanceRowDto>([], totalCount, request.PageNumberValue, request.PageSizeValue)
            );
        }

        // Only for the page in hand. Ageing needs every movement behind a balance, and a tenant-wide
        // fetch would drag years of ledger through memory to draw fifty rows.
        var accountIds = rows.Select(r => r.AccountId).ToList();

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

        var today = timeProvider.GetUtcToday();

        var agingByAccount = movements
            .GroupBy(m => m.CurrentAccountId)
            .ToDictionary(
                g => g.Key,
                g =>
                    CurrentAccountAging.Age(
                        g.Select(m => new LedgerMovement(DateOnly.FromDateTime(m.OccurredAt.UtcDateTime), m.Amount)),
                        today
                    )
            );

        var items = rows.Select(r =>
            {
                var aging = agingByAccount.GetValueOrDefault(r.AccountId);

                // Checked in the limit's own register: a lira cap says nothing about a gold debt.
                var limitUnit = r.CreditLimitUnit ?? agedUnit;
                var balanceInLimitUnit = r.Balances.FirstOrDefault(b => b.Unit == limitUnit)?.Balance ?? 0m;

                return new CustomerBalanceRowDto(
                    r.CustomerId,
                    r.CustomerFullName,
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
            .ToList();

        return Result.Success(
            new PaginatedList<CustomerBalanceRowDto>(items, totalCount, request.PageNumberValue, request.PageSizeValue)
        );
    }
}
