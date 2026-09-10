using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultOptions;

/// <summary>
/// Every open drawer this user could address, for a picker.
/// </summary>
/// <remarks>
/// <para>Separate from <c>GetVaults</c>, which is the admin screen behind <c>TenantAdminPolicy</c> and
/// carries assignment counts and closed drawers. A seller starting a transfer has to name a drawer
/// they are <i>not</i> assigned to — that is the whole point of a mode that asks for approval — so
/// they need a list that admin policy would refuse them.</para>
///
/// <para><b>Narrowed to the caller's own store when they have one.</b> A transfer between stores is
/// refused anyway, so offering another branch's drawers would be a list of choices that only ever
/// produce an error — and it would tell a counter seller the names of every drawer in the company.
/// A tenant admin has no store and sees them all.</para>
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

        // An admin reaches every drawer in the tenant — the same rule VaultAccess applies — so they
        // are "assigned" to all of them here. Without this the source picker is empty for exactly the
        // people who can fix a drawer nobody else can.
        var reachesEverything = currentUser.IsAnyAdmin;

        var options = await context
            .Vaults.AsNoTracking()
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
                reachesEverything || v.AssignedUsers.Any(u => u.UserId == currentUser.UserId)
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<VaultOptionDto>>(options);
    }
}
