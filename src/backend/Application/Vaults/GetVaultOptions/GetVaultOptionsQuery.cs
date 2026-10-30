using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultOptions;

/// <summary>
/// Every open vault this user could address — drawers and bank accounts alike — for a picker.
/// </summary>
/// <remarks>
/// <para>Separate from <c>GetVaults</c>, which is the admin screen behind <c>TenantAdminPolicy</c> and
/// carries assignment counts and closed drawers: a seller needs a list that admin policy would refuse
/// them.</para>
///
/// <para><b>Narrowed to the caller's own store when they have one.</b> Offering another branch's
/// drawers would tell a counter seller the names of every drawer in the company. A tenant admin has no
/// store and sees them all. A transfer is the exception, because it names the other store's kasa — it
/// has its own list, <c>GetTransferVaultsQuery</c>.</para>
///
/// <para><b>Both kinds, and the store narrowing is what keeps that honest.</b> An account stands in no
/// branch, so a caller who has one drops every account by the same clause that drops another branch's
/// drawers. Callers narrow further for their own reasons: a count offers the drawers the caller works;
/// a collection offers the drawers they do, and takes the tenant's accounts from <c>GetBankAccounts</c>,
/// which names every account to every role. Those are the pickers' rules, not this list's.</para>
/// </remarks>
public sealed record GetVaultOptionsQuery : IQuery<IReadOnlyList<VaultOptionDto>>, ITenantScoped;

internal sealed class GetVaultOptionsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultOptionsQuery, IReadOnlyList<VaultOptionDto>>
{
    public async Task<Result<IReadOnlyList<VaultOptionDto>>> Handle(
        GetVaultOptionsQuery request,
        CancellationToken cancellationToken
    )
    {
        var storeId = currentUser.StoreId;

        var workable = context.Vaults.OfAnyKind().Accessible(currentUser);

        var options = await VaultOptionList.ReadAsync(
            context
                .Vaults
                // Both kinds, and that is the point of this list: a count and a collection reach a bank
                // account as readily as a drawer. Which of them a given picker offers is the picker's
                // own rule.
                .OfAnyKind()
                // A bank account stands in no store, so this narrowing drops it for anyone who has one —
                // which is exactly the visibility the tenant asked for, and is said here rather than left
                // to fall out of a null comparison nobody would think to look at.
                .WhereIf(storeId, v => v.StoreId == storeId!.Value),
            workable,
            cancellationToken
        );

        return Result.Success(options);
    }
}
