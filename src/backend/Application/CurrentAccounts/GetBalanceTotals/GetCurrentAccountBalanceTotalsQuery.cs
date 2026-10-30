using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.CurrentAccounts.GetBalanceTotals;

/// <summary>
/// What the balance list adds up to: per register, how much the tenant is owed and how much it owes.
/// </summary>
/// <remarks>
/// <para>The answer to "atölyelere toplam borcum ne kadar" without opening a card at a time: narrow
/// the list to workshops and read the top line.</para>
///
/// <para><b>Owed and owing are never netted, and neither are the registers.</b> A tenant owed 40 g of
/// has by its customers and owing 900 g to its workshops is not "860 g down" in any sense it can act
/// on — one is a call list and the other a payment run — and grams and lira share no scale at all.</para>
///
/// <para>Narrowed by the list's own filter (<see cref="IBalanceFilter"/>), so it sums the rows the
/// table is showing, every page of them.</para>
/// </remarks>
public sealed record GetCurrentAccountBalanceTotalsQuery
    : IQuery<IReadOnlyList<CurrentAccountBalanceTotalDto>>,
        ITenantScoped,
        IBalanceFilter
{
    public string? SearchTerm { get; init; }

    /// <summary>
    /// Nullable because minimal-API binding makes a non-nullable value type on an
    /// <c>[AsParameters]</c> record required.
    /// </summary>
    public CounterpartyBalanceFilter? BalanceState { get; init; }

    /// <inheritdoc cref="BalanceState" path="/summary"/>
    public CounterpartyRole? Role { get; init; }
}

internal sealed class GetCurrentAccountBalanceTotalsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser
) : IQueryHandler<GetCurrentAccountBalanceTotalsQuery, IReadOnlyList<CurrentAccountBalanceTotalDto>>
{
    public async Task<Result<IReadOnlyList<CurrentAccountBalanceTotalDto>>> Handle(
        GetCurrentAccountBalanceTotalsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Summed in SQL over the balance rows — one per account and register — never over the ledger:
        // a balance is already the sum of its entries.
        var totals = await context
            .CurrentAccounts.AsNoTracking()
            .ApplyBalanceFilters(request, context.Counterparties, currentUser)
            .SelectMany(a => a.Balances)
            .Where(b => b.Balance != 0)
            .GroupBy(b => b.Unit)
            .Select(g => new CurrentAccountBalanceTotalDto(
                g.Key,
                // Positive means the card owes the tenant — the ledger's one sign convention.
                g.Sum(b => b.Balance > 0 ? b.Balance : 0m),
                g.Sum(b => b.Balance < 0 ? -b.Balance : 0m)
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<CurrentAccountBalanceTotalDto>>([.. totals.OrderBy(t => t.Unit)]);
    }
}
