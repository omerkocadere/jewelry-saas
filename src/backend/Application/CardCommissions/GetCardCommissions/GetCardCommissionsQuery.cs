using KuyumSmart.Application.CardCommissions.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CardCommissions.GetCardCommissions;

/// <summary>
/// Every active terminal's commission sheet — what each bank takes for each instalment run.
/// </summary>
/// <remarks>
/// <para><b>Read by the counter, not only by the settings screen.</b> The tender dialog asks for it
/// on every card line to fill in the rate and to know which instalment runs this bank actually sells.
/// That is why it is cached and why its endpoint is open to any tenant role, unlike the neighbouring
/// valuation sheet: a bank's published rate is not the tenant's margin, and the seller has been typing
/// it by hand all along.</para>
///
/// <para><b>A block per active account, rows or no rows.</b> An account the tenant has not configured
/// comes back with an empty list rather than being left out, so the screen renders every terminal it
/// could configure and the counter can tell "this bank has no sheet" from "no such bank" — the two
/// call for different behaviour, one falls back to typing a rate and the other is a bug.</para>
/// </remarks>
public sealed record GetCardCommissionsQuery
    : IQuery<IReadOnlyList<BankCardCommissionsDto>>,
        ITenantScoped,
        ICacheableQuery
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.CardCommissions, CacheTags.BankAccounts];

    string ICacheableQuery.CacheKey => "GetCardCommissionsQuery";
}

internal sealed class GetCardCommissionsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCardCommissionsQuery, IReadOnlyList<BankCardCommissionsDto>>
{
    public async Task<Result<IReadOnlyList<BankCardCommissionsDto>>> Handle(
        GetCardCommissionsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Closed accounts are left out here, unlike GetBankAccounts which returns them flagged. That
        // list feeds a picker which must still name the account an old fiş points at; this one is a
        // sheet of rates for terminals the tenant is going to charge cards on tomorrow.
        var accounts = await context
            .Vaults.AsNoTracking()
            .BankAccounts()
            .Where(v => v.IsActive)
            .OrderBy(v => v.Name)
            .Select(v => new { v.Id, v.Name })
            .ToListAsync(cancellationToken);

        var rows = await context
            .CardCommissionRates.AsNoTracking()
            .OrderBy(r => r.Instalments)
            .Select(r => new
            {
                r.VaultId,
                r.Instalments,
                r.Rate,
            })
            .ToListAsync(cancellationToken);

        var byAccount = rows.GroupBy(r => r.VaultId)
            .ToDictionary(
                g => g.Key,
                g =>
                    (IReadOnlyList<CardCommissionRowDto>)
                        [.. g.Select(r => new CardCommissionRowDto(r.Instalments, r.Rate))]
            );

        IReadOnlyList<BankCardCommissionsDto> sheets =
        [
            .. accounts.Select(a => new BankCardCommissionsDto(a.Id, a.Name, byAccount.GetValueOrDefault(a.Id, []))),
        ];

        return Result.Success(sheets);
    }
}
