using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Customers.GetCustomer360;

/// <summary>
/// The 360 header on a customer card: what this customer has been worth, and where they stand today.
/// </summary>
/// <param name="UpcomingDays">How far ahead the "yaklaşan tarihler" strip looks.</param>
public sealed record GetCustomer360Query(int CustomerId, int UpcomingDays = 90)
    : IQuery<Customer360Dto>,
        ITenantScoped;

internal sealed class GetCustomer360QueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IQueryHandler<GetCustomer360Query, Customer360Dto>
{
    public async Task<Result<Customer360Dto>> Handle(GetCustomer360Query request, CancellationToken cancellationToken)
    {
        var customer = await context
            .Customers.AsNoTracking()
            .Where(c => c.Id == request.CustomerId)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                AccountId = (int?)c.CurrentAccount!.Id,
                Balances = c.CurrentAccount.Balances.Where(b => b.Balance != 0)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                SpecialDates = c.SpecialDates.Select(d => new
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

        // Until the POS phase ships there is no sale document to total, so the trade figures are read
        // off the ledger: every sale that touched this account, in the unit it was settled in. That
        // undercounts a customer who always pays cash — the shape of the answer is right, the source
        // changes to SaleDocument in the sales phase without moving this contract.
        var sales = await context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == customer.AccountId && e.EntryType == CurrentAccountEntryType.Sale)
            .GroupBy(e => e.Unit)
            .Select(g => new
            {
                Unit = g.Key,
                Total = g.Sum(e => e.Amount),
                Count = g.Count(),
                LastAt = g.Max(e => (DateTimeOffset?)e.OccurredAt),
            })
            .ToListAsync(cancellationToken);

        var currencySales = sales.Where(s => s.Unit.IsCurrency()).ToList();

        var totalPurchases = currencySales.Sum(s => s.Total);
        var documentCount = sales.Sum(s => s.Count);
        var pureGoldGrams = sales.Where(s => s.Unit == SettlementUnit.PureGoldGram).Sum(s => s.Total);
        var lastPurchaseAt = sales.Max(s => s.LastAt);

        var today = timeProvider.GetUtcToday();
        var window = SpecialDateWindow.Occurrences(today, request.UpcomingDays).ToHashSet();

        var upcoming = customer
            .SpecialDates.Where(d => window.Contains(new MonthDay(d.Date.Month, d.Date.Day)))
            .Select(d => new CustomerSpecialDateDto(
                d.Id,
                d.Kind,
                d.Date,
                d.Label,
                SpecialDateWindow.DaysUntil(today, new MonthDay(d.Date.Month, d.Date.Day))
            ))
            .OrderBy(d => d.DaysUntil)
            .ToList();

        return Result.Success(
            new Customer360Dto(
                customer.Id,
                customer.FullName,
                totalPurchases,
                pureGoldGrams,
                documentCount,
                documentCount == 0 ? 0m : Math.Round(totalPurchases / documentCount, 2, MidpointRounding.AwayFromZero),
                lastPurchaseAt,
                customer.Balances,
                upcoming
            )
        );
    }
}
