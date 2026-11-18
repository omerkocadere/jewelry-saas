using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;

namespace KuyumSmart.Application.VaultTransfers.GetVaults;

/// <summary>
/// Every drawer and account a transfer may name, as either end — for the transfer dialog and its
/// detail.
/// </summary>
/// <remarks>
/// <para><b>Wider than <c>GetVaultOptions</c> by exactly one thing: another store's kasa.</b> A transfer
/// may cross stores, so a caller who stands in a store must be able to name the kasa of the one next
/// door — the place value is received. They still do not see that store's other drawers or the tenant's
/// accounts, which would tell a counter seller the names of every drawer in the company. A kasa is named
/// for its store, and a store's name is already known to everyone who sends it a product.</para>
///
/// <para>A tenant admin has no store and sees every vault. Anyone else also sees the drawers they work,
/// wherever those stand. The list is <c>VaultTransferAccess.NameableBy</c>, the rule the create command
/// refuses a target by, so the picker never offers what the server would refuse.</para>
///
/// <para><c>CanWork</c> is the same flag the other pickers carry: the source of a transfer is a drawer
/// the caller works, and the screen that decides whether to offer "Onayla" asks the same question of the
/// target.</para>
/// </remarks>
public sealed record GetTransferVaultsQuery : IQuery<IReadOnlyList<VaultOptionDto>>, ITenantScoped;

internal sealed class GetTransferVaultsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetTransferVaultsQuery, IReadOnlyList<VaultOptionDto>>
{
    public async Task<Result<IReadOnlyList<VaultOptionDto>>> Handle(
        GetTransferVaultsQuery request,
        CancellationToken cancellationToken
    )
    {
        var workable = context.Vaults.OfAnyKind().Accessible(currentUser);

        var options = await VaultOptionList.ReadAsync(
            context
                .Vaults
                // Both kinds: a transfer moves money between a drawer and an account as readily as
                // between two drawers.
                .OfAnyKind()
                .NameableBy(workable, currentUser),
            workable,
            cancellationToken
        );

        return Result.Success(options);
    }
}
