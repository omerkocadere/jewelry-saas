using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultOptions;

/// <summary>
/// Every open vault this user could address — drawers and bank accounts alike — for a picker.
/// </summary>
/// <remarks>
/// <para>Separate from <c>GetVaults</c>, which is the admin screen behind <c>TenantAdminPolicy</c> and
/// carries assignment counts and closed drawers. A seller starting a transfer has to name a drawer
/// they do <i>not</i> work — that is the whole point of a mode that asks for approval — so they need a
/// list that admin policy would refuse them.</para>
///
/// <para><b>Narrowed to the caller's own store when they have one.</b> A transfer between stores is
/// refused anyway, so offering another branch's drawers would be a list of choices that only ever
/// produce an error — and it would tell a counter seller the names of every drawer in the company.
/// A tenant admin has no store and sees them all.</para>
///
/// <para><b>Both kinds, and the store narrowing is what keeps that honest.</b> An account stands in no
/// branch, so a caller who has one drops every account by the same clause that drops another branch's
/// drawers. Callers narrow further for their own reasons: a transfer offers drawers the caller does
/// not work; a collection offers the drawers they do, and takes the shop's accounts from
/// <c>GetBankAccounts</c>, which names every account to every role. Those are the pickers' rules, not
/// this list's.</para>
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

        // The flag is VaultAccess's own answer, inlined as a subquery — not a restatement of it, which
        // is how a picker came to offer a drawer the post would then refuse.
        var workable = context.Vaults.OfAnyKind().Accessible(currentUser);

        var options = await context
            .Vaults.AsNoTracking()
            // Both kinds, and that is the point of this list: a transfer moves money between a drawer
            // and an account as readily as between two drawers. Which of them a given picker offers is
            // the picker's own rule.
            .OfAnyKind()
            .Where(v => v.IsActive)
            // A bank account stands in no store, so this narrowing drops it for anyone who has one —
            // which is exactly the visibility the shop asked for, and is said here rather than left to
            // fall out of a null comparison nobody would think to look at.
            .WhereIf(storeId, v => v.StoreId == storeId!.Value)
            .OrderBy(v => v.Name)
            .Select(v => new VaultOptionDto(
                v.Id,
                v.Name,
                v.Code,
                v.Kind,
                v.StoreId,
                workable.Any(w => w.Id == v.Id),
                v.IsStoreDefault
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<VaultOptionDto>>(options);
    }
}
