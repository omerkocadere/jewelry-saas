using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Customers.SearchCustomers;

/// <summary>Type-ahead customer lookup for the counter.</summary>
/// <remarks>
/// Separate from <c>GetCustomersQuery</c> rather than a thin mode of it: this one runs on every
/// keystroke while a customer waits, so it returns a handful of rows and one balance instead of tags,
/// cities and a total count nobody is reading mid-sale.
/// </remarks>
public sealed record SearchCustomersQuery(string? Term, int Limit = 10) : IQuery<List<CustomerOptionDto>>, ITenantScoped;

internal sealed class SearchCustomersQueryHandler(IApplicationDbContext context)
    : IQueryHandler<SearchCustomersQuery, List<CustomerOptionDto>>
{
    /// <summary>Enough to choose from on a phone; more is a list nobody scrolls.</summary>
    private const int MaxLimit = 25;

    public async Task<Result<List<CustomerOptionDto>>> Handle(
        SearchCustomersQuery request,
        CancellationToken cancellationToken
    )
    {
        var term = request.Term?.Trim();
        var digits = CustomerPhoneNumber.ToSearchDigits(term);
        var searchesByPhone = !string.IsNullOrEmpty(digits);

        var customers = await context
            .Customers.WhereIf(
                term,
                c =>
                    c.FullName.Contains(term!)
                    || (searchesByPhone && c.PhoneNumber != null && c.PhoneNumber.Contains(digits!))
            )
            .OrderBy(c => c.FullName)
            .Take(Math.Clamp(request.Limit, 1, MaxLimit))
            .AsNoTracking()
            .Select(c => new CustomerOptionDto(
                c.Id,
                c.FullName,
                c.PhoneNumber,
                // Shown beside the name: a seller picking a customer mid-sale has to see that they
                // already owe 40,000 before the goods leave the counter, not after.
                c.CurrentAccount!.Balances.Where(b => b.Unit == SettlementUnit.TRY)
                    .Select(b => b.Balance)
                    .FirstOrDefault()
            ))
            .ToListAsync(cancellationToken);

        return Result.Success(customers);
    }
}
