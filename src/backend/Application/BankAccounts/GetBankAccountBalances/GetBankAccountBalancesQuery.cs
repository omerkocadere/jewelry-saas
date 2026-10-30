using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.BankAccounts.GetBankAccountBalances;

/// <summary>
/// The tenant's bank accounts and what stands in each — the Banka Hesapları screen's own read.
/// </summary>
/// <remarks>
/// <para><b>Why this is not a field on <c>GetBankAccounts</c>.</b> That one answers "which account may
/// I name", is read by every tenant role to fill the settlement picker on a card tender, and is
/// cached because it changes about never. This one answers "what do my accounts hold", is an owner's
/// question, and changes on every card sale. Same rows, two questions, two authorizations — and a
/// balance riding along on the picker would hand every seller the tenant's bank position, which is the
/// one thing the tenant asked to keep to itself.</para>
///
/// <para><b>Not cacheable</b>, for <c>GetMyVaults</c>' reason word for word: a balance that is thirty
/// seconds stale is one somebody will act on. It would also need invalidating from every sale
/// command, and the first one forgotten is a figure that is quietly wrong with nothing on screen to
/// say so.</para>
///
/// <para>Closed accounts stay, flagged — money does not leave an account because the tenant stopped
/// using it, and an account still holding something is exactly the one an owner needs to see.</para>
/// </remarks>
public sealed record GetBankAccountBalancesQuery : IQuery<IReadOnlyList<BankAccountBalanceDto>>, ITenantScoped;

internal sealed class GetBankAccountBalancesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetBankAccountBalancesQuery, IReadOnlyList<BankAccountBalanceDto>>
{
    public async Task<Result<IReadOnlyList<BankAccountBalanceDto>>> Handle(
        GetBankAccountBalancesQuery request,
        CancellationToken cancellationToken
    )
    {
        var accounts = await context
            .Vaults.AsNoTracking()
            .BankAccounts()
            .Select(v => new
            {
                Row = new BankAccountRow(v.Id, v.Name, v.Currency!.Value),
                v.Iban,
                v.IsActive,
            })
            .ToListAsync(cancellationToken);

        var ids = accounts.Select(a => a.Row.VaultId).ToList();

        var balances = await VaultBalanceRows.RowsAsync(
            context.VaultBalances.AsNoTracking().Where(b => ids.Contains(b.VaultId)),
            cancellationToken
        );

        // The shared fold, so this screen and Varlıklarım cannot print different figures for the same
        // account. The IBAN and the open flag are this screen's alone, joined back by id.
        var detail = accounts.ToDictionary(a => a.Row.VaultId);

        var rows = BankAccountHoldings
            .Of([.. accounts.Select(a => a.Row)], balances)
            .Select(held => new BankAccountBalanceDto(
                held.Account.VaultId,
                held.Account.Name,
                detail[held.Account.VaultId].Iban,
                held.Currency,
                detail[held.Account.VaultId].IsActive,
                held.Amount
            ))
            .ToList();

        return Result.Success<IReadOnlyList<BankAccountBalanceDto>>(rows);
    }
}
