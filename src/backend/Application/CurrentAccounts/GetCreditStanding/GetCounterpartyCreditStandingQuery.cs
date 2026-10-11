using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.CurrentAccounts.GetCreditStanding;

/// <summary>
/// Where one customer stands against their risk limit — the POS asks the moment a name goes on the fiş.
/// </summary>
/// <remarks>
/// Separate from the customer card and the balances list: the counter needs the limit and the open
/// balances together, mid-sale, and nothing else — tags, dates and measurements are a payload nobody
/// reads with a customer waiting. Deliberately not cached, for the same reason the customer list is
/// not: a balance moves with every collection, and a stale one warns about a debt already settled.
/// </remarks>
public sealed record GetCounterpartyCreditStandingQuery : IQuery<CounterpartyCreditStandingDto>, ITenantScoped
{
    public int CounterpartyId { get; init; }
}

internal sealed class GetCounterpartyCreditStandingQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartyCreditStandingQuery, CounterpartyCreditStandingDto>
{
    public async Task<Result<CounterpartyCreditStandingDto>> Handle(
        GetCounterpartyCreditStandingQuery request,
        CancellationToken cancellationToken
    )
    {
        // Through the card rule: a supplier's balances answer a seller as an account that owes
        // nothing, the same answer as no account at all — see CounterpartyAccess.
        var standing = await context
            .CurrentAccounts.AsNoTracking()
            .VisibleTo(currentUser)
            .Where(a => a.CounterpartyId == request.CounterpartyId)
            .Select(a => new CounterpartyCreditStandingDto(
                a.CreditLimit,
                a.CreditLimitUnit,
                a.Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList()
            ))
            .FirstOrDefaultAsync(cancellationToken);

        // No account is an answer, not a failure: a customer without one owes nothing and has no
        // limit, which is exactly where a new customer stands. A 404 here put "3 numaralı müşterinin
        // cari hesabı bulunmuyor" on a seller's screen mid-sale, about somebody they had just picked
        // out of a list — and the counter has nothing useful to do with that. Customers created before
        // an account was opened alongside them are the ones it fires for; CompleteSaleDocumentCommand
        // opens theirs the moment a fiş needs one.
        return Result.Success(standing ?? new CounterpartyCreditStandingDto(null, null, []));
    }
}
