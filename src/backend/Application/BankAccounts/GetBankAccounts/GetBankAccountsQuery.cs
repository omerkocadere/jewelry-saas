using KuyumSmart.Application.BankAccounts.Common;

namespace KuyumSmart.Application.BankAccounts.GetBankAccounts;

/// <summary>The shop's bank accounts, closed ones flagged rather than hidden.</summary>
/// <remarks>
/// Cacheable: a handful of rows that change about never, read on every POS load. Closed accounts are
/// returned flagged — a fiş written while one was open still has to name it, and filtering here would
/// leave a transfer line reading as landing nowhere.
/// </remarks>
public sealed record GetBankAccountsQuery : IQuery<IReadOnlyList<BankAccountDto>>, ITenantScoped, ICacheableQuery
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.BankAccounts];

    string ICacheableQuery.CacheKey => "GetBankAccountsQuery";
}

internal sealed class GetBankAccountsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetBankAccountsQuery, IReadOnlyList<BankAccountDto>>
{
    public async Task<Result<IReadOnlyList<BankAccountDto>>> Handle(
        GetBankAccountsQuery request,
        CancellationToken cancellationToken
    )
    {
        var accounts = await context
            .BankAccounts.AsNoTracking()
            .OrderBy(a => a.Name)
            .Select(a => new BankAccountDto(a.Id, a.Name, a.Iban, a.Currency, a.IsActive))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<BankAccountDto>>(accounts);
    }
}
