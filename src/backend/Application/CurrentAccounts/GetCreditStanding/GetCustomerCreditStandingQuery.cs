using KuyumSmart.Application.CurrentAccounts.Common;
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
public sealed record GetCustomerCreditStandingQuery : IQuery<CustomerCreditStandingDto>, ITenantScoped
{
    public int CustomerId { get; init; }
}

internal sealed class GetCustomerCreditStandingQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCustomerCreditStandingQuery, CustomerCreditStandingDto>
{
    public async Task<Result<CustomerCreditStandingDto>> Handle(
        GetCustomerCreditStandingQuery request,
        CancellationToken cancellationToken
    )
    {
        var standing = await context
            .CurrentAccounts.AsNoTracking()
            .Where(a => a.CustomerId == request.CustomerId)
            .Select(a => new CustomerCreditStandingDto(
                a.CreditLimit,
                a.CreditLimitUnit,
                a.Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList()
            ))
            .FirstOrDefaultAsync(cancellationToken);

        if (standing is null)
            return Result.Failure<CustomerCreditStandingDto>(CurrentAccountErrors.NotFound(request.CustomerId));

        return Result.Success(standing);
    }
}
