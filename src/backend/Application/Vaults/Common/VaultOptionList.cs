using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The picker's rows: one projection for every list that names vaults in a dropdown.
/// </summary>
/// <remarks>
/// Which vaults a list may name is the caller's rule — a seller's own store, every store's kasa — and
/// is passed in already narrowed. What a row says about each is not: <c>CanWork</c> is
/// <c>VaultAccess</c>'s own answer, inlined as a subquery rather than restated, which is how a picker
/// once offered a drawer the post would then refuse.
/// </remarks>
internal static class VaultOptionList
{
    public static async Task<IReadOnlyList<VaultOptionDto>> ReadAsync(
        IQueryable<Vault> vaults,
        IQueryable<Vault> workable,
        CancellationToken cancellationToken
    ) =>
        await vaults
            .AsNoTracking()
            .Where(v => v.IsActive)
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
}
