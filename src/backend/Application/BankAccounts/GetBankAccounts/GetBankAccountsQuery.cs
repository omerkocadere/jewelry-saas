using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.BankAccounts.GetBankAccounts;

/// <summary>The tenant's bank accounts, closed ones flagged rather than hidden.</summary>
/// <remarks>
/// <para>Cacheable: a handful of rows that change about never, read on every POS load. Closed accounts
/// are returned flagged — a fiş written while one was open still has to name it, and filtering here
/// would leave a transfer line reading as landing nowhere.</para>
///
/// <para><b>Names only, never balances.</b> This is what every tenant role reads to fill the settlement
/// picker on a card tender, and naming the account money lands in is a different question from knowing
/// how much is in it. The balance lives behind <c>GetBankAccountBalances</c> and its admin policy.</para>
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
            .Vaults.AsNoTracking()
            .BankAccounts()
            .OrderBy(v => v.Name)
            .Select(v => new BankAccountDto(v.Id, v.Name, v.Iban, v.Currency!.Value, v.IsActive))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<BankAccountDto>>(accounts);
    }
}
