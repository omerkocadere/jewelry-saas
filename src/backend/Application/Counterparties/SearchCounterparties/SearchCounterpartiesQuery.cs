using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.SearchCounterparties;

/// <summary>Type-ahead customer lookup for the counter.</summary>
/// <remarks>
/// Separate from <c>GetCounterpartiesQuery</c> rather than a thin mode of it: this one runs on every
/// keystroke while a customer waits, so it returns a handful of rows and their open balances instead
/// of tags, cities and a total count nobody is reading mid-sale.
/// </remarks>
/// <param name="SuppliersOnly">
/// Narrows to wholesalers and workshops — the picker of a stock purchase, which may name no other
/// card. Unset, every card the caller may see: the counter's picker, where an owner selling to a
/// wholesaler finds them beside the customers.
/// </param>
public sealed record SearchCounterpartiesQuery(string? Term, int Limit = 10, bool SuppliersOnly = false)
    : IQuery<List<CounterpartyOptionDto>>,
        ITenantScoped;

internal sealed class SearchCounterpartiesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<SearchCounterpartiesQuery, List<CounterpartyOptionDto>>
{
    /// <summary>Enough to choose from on a phone; more is a list nobody scrolls.</summary>
    private const int MaxLimit = 25;

    public async Task<Result<List<CounterpartyOptionDto>>> Handle(
        SearchCounterpartiesQuery request,
        CancellationToken cancellationToken
    )
    {
        // A seller's search never returns a supplier's card, whatever it asks for — see CounterpartyAccess.
        var counterparties = await context
            .Counterparties.VisibleTo(currentUser)
            .WhereIf(request.SuppliersOnly, c => c.Role != CounterpartyRole.Customer)
            .WhereMatchesSearch(request.Term)
            .OrderBy(c => c.FullName)
            .ThenBy(c => c.Id)
            .Take(Math.Clamp(request.Limit, 1, MaxLimit))
            .AsNoTracking()
            .Select(c => new CounterpartyOptionDto(
                c.Id,
                c.FullName,
                c.Role,
                c.PhoneNumber,
                // Every open balance, not the lira one: a seller picking a customer mid-sale has to
                // see what they already owe before the goods leave the counter — and a dollar debt
                // hidden behind a TRY-only column is exactly what this list exists to prevent.
                c.CurrentAccount!.Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList()
            ))
            .ToListAsync(cancellationToken);

        return Result.Success(counterparties);
    }
}
