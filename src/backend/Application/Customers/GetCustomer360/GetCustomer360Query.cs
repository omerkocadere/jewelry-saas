using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Customers.GetCustomer360;

/// <summary>
/// The 360 header on a customer card: what this customer has been worth, and where they stand today.
/// </summary>
/// <param name="UpcomingDays">How far ahead the "yaklaşan tarihler" strip looks.</param>
public sealed record GetCustomer360Query(int CustomerId, int UpcomingDays = 90) : IQuery<Customer360Dto>, ITenantScoped;

internal sealed class GetCustomer360QueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetCustomer360Query, Customer360Dto>
{
    public async Task<Result<Customer360Dto>> Handle(GetCustomer360Query request, CancellationToken cancellationToken)
    {
        // A supplier's card reads as not found to a seller — see CustomerAccess.
        var customer = await context
            .Customers.AsNoTracking()
            .VisibleTo(currentUser)
            .Where(c => c.Id == request.CustomerId)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                Balances = c.CurrentAccount!.Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                SpecialDates = c
                    .SpecialDates.Select(d => new
                    {
                        d.Id,
                        d.Kind,
                        d.Date,
                        d.Label,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
            return Result.Failure<Customer360Dto>(CustomerErrors.NotFound(request.CustomerId));

        // Off the documents, not the ledger. Reading `Sale` entries would count only what went on
        // account, so a customer who always pays cash showed as never having bought anything — the
        // opposite of what a 360 is for. Cancelled fişler are excluded: a reversed sale is not trade.
        //
        // TotalPurchases sums only documents in the tenant's preferred currency — the sales summary's
        // own rule, for the same reason: a sum across currencies is a number in no unit, and stamping
        // one currency's symbol on it made the wrong magnitude look authoritative. The DTO names the
        // currency so the label cannot lie. The has, the count and the last date still span every
        // document — has is counted in metal, and "how many times / how recently" has no currency.
        var currency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        var trade = await context
            .SaleDocuments.AsNoTracking()
            .Where(d => d.CustomerId == request.CustomerId && d.Status == SaleDocumentStatus.Completed)
            .GroupBy(d => 1)
            .Select(g => new
            {
                Total = g.Sum(d => d.Currency == currency ? d.ItemsTotal : 0m),
                Count = g.Count(),
                LastAt = g.Max(d => (DateTimeOffset?)d.OccurredAt),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var totalPurchases = trade?.Total ?? 0m;
        var documentCount = trade?.Count ?? 0;
        var lastPurchaseAt = trade?.LastAt;

        // What left the shop to them, as goods: the fişler' own item lines, money handed back excluded,
        // per register. Metal they sold *to* the shop arrives as tenders — the opposite trade — and
        // must not add to what they bought. A watch carries no has, so fixed-cost fişler are out. One
        // unvalued line leaves its register unknown rather than partly summed.
        var goods = await context
            .SaleDocuments.AsNoTracking()
            .Where(d =>
                d.CustomerId == request.CustomerId
                && d.Status == SaleDocumentStatus.Completed
                && d.Kind != SaleKind.FixedCost
            )
            .SelectMany(d => d.Items.Where(i => i.Kind != ValuableKind.Cash), (d, i) => new { d.Kind, i.FineValue })
            .GroupBy(x => x.Kind)
            .Select(g => new
            {
                Kind = g.Key,
                Fine = g.Sum(x => x.FineValue),
                Unvalued = g.Count(x => x.FineValue == null),
            })
            .ToListAsync(cancellationToken);

        List<FineTotalDto> hasBought =
        [
            .. goods
                .Where(g => g.Kind.ToFineMetal() is not null)
                .OrderBy(g => g.Kind)
                .Select(g => new FineTotalDto(
                    g.Kind.ToFineMetal()!.Value.ToSettlementUnit(),
                    g.Unvalued == 0 ? g.Fine ?? 0m : null
                )),
        ];

        var today = timeProvider.GetUtcToday();
        var window = SpecialDateWindow.Occurrences(today, request.UpcomingDays).ToHashSet();

        var upcoming = customer
            .SpecialDates.Where(d => window.Contains(MonthDay.Of(d.Date)))
            .Select(d => new CustomerSpecialDateDto(
                d.Id,
                d.Kind,
                d.Date,
                d.Label,
                SpecialDateWindow.DaysUntil(today, MonthDay.Of(d.Date))
            ))
            .OrderBy(d => d.DaysUntil)
            .ToList();

        // Built in full and then gated. The card is opened at the counter, mid-sale, and a piece's has
        // gives away its işçilik — what a seller may read off it is EarningsConfidentiality's to say.
        return Result.Success(
            EarningsConfidentiality.Redact(
                new Customer360Dto(
                    customer.Id,
                    customer.FullName,
                    currency,
                    totalPurchases,
                    hasBought,
                    documentCount,
                    lastPurchaseAt,
                    customer.Balances,
                    upcoming
                ),
                currentUser.CanSeeEarnings
            )
        );
    }
}
