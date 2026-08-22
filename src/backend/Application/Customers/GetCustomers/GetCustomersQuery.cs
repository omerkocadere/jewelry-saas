using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.CustomerTags.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.GetCustomers;

/// <summary>The customer list — paginated, filtered, with each customer's open balances.</summary>
/// <remarks>
/// Deliberately not cached. Every row carries current-account balances, and those move with each
/// collection taken at the counter; a cached list is a list that tells a seller a settled customer
/// still owes money.
/// </remarks>
public sealed record GetCustomersQuery : QueryParamsBase, IQuery<PaginatedList<CustomerListItemDto>>, ITenantScoped
{
    public CustomerType? Type { get; init; }

    public string? City { get; init; }

    /// <summary>Customers carrying any of these tags.</summary>
    public int[]? TagIds { get; init; }

    public CustomerBalanceFilter? BalanceState { get; init; }

    /// <summary>KVKK marketing consent. The filter behind "who may we message".</summary>
    public bool? MarketingConsent { get; init; }
}

internal sealed class GetCustomersQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCustomersQuery, PaginatedList<CustomerListItemDto>>
{
    public async Task<Result<PaginatedList<CustomerListItemDto>>> Handle(
        GetCustomersQuery request,
        CancellationToken cancellationToken
    )
    {
        var term = request.SearchTerm?.Trim();

        // A phone number is stored canonically, so "0532 111" has to be reduced the same way before it
        // can match. Without this the search box finds nothing the moment someone types a space.
        var digits = term is null ? null : string.Concat(term.Where(char.IsAsciiDigit));
        var searchesByPhone = !string.IsNullOrEmpty(digits);

        var query = context
            .Customers.WhereIf(
                term,
                c =>
                    c.FullName.Contains(term!)
                    || (searchesByPhone && c.PhoneNumber != null && c.PhoneNumber.Contains(digits!))
            )
            .WhereIf(request.Type, c => c.Type == request.Type!.Value)
            .WhereIf(request.City, c => c.City == request.City)
            .WhereIf(request.TagIds, c => c.TagLinks.Any(l => request.TagIds!.Contains(l.CustomerTagId)))
            .WhereIf(request.MarketingConsent, c => c.MarketingConsent == request.MarketingConsent!.Value)
            // Judged across every unit: a customer who owes 12 g of has and nothing in lira is a debtor.
            .WhereIf(
                request.BalanceState == CustomerBalanceFilter.Debtor,
                c => c.CurrentAccount!.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(
                request.BalanceState == CustomerBalanceFilter.Creditor,
                c => c.CurrentAccount!.Balances.Any(b => b.Balance < 0) && !c.CurrentAccount.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(
                request.BalanceState == CustomerBalanceFilter.Settled,
                c => !c.CurrentAccount!.Balances.Any(b => b.Balance != 0)
            );

        // Counted on the entity query, before the per-row subqueries are projected: a COUNT that drags
        // the balance and tag lookups along with it pays for data nobody reads.
        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(request.OrderBy ?? nameof(Customer.FullName))
            .Skip((request.PageNumberValue - 1) * request.PageSizeValue)
            .Take(request.PageSizeValue)
            .AsNoTracking()
            .Select(c => new CustomerListItemDto(
                c.Id,
                c.FullName,
                c.Type,
                c.PhoneNumber,
                c.City,
                c.MarketingConsent,
                c.TagLinks.Select(l => new CustomerTagChipDto(l.Tag!.Id, l.Tag.Name, l.Tag.Color)).ToList(),
                // Only what is open. A settled customer shows no chips rather than a row of zeros —
                // the list is scanned for who owes what.
                c.CurrentAccount!.Balances.Where(b => b.Balance != 0)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                c.CurrentAccount.Entries.Max(e => (DateTimeOffset?)e.OccurredAt)
            ))
            .ToListAsync(cancellationToken);

        return Result.Success(
            new PaginatedList<CustomerListItemDto>(items, totalCount, request.PageNumberValue, request.PageSizeValue)
        );
    }
}
