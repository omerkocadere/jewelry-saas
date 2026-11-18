using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// A read that covers some of the drawers: one by id, one store's, or every one the reader may work.
/// </summary>
public interface IVaultScope
{
    /// <summary>One vault, by id — a drawer, or a bank account the reader opened from Banka.</summary>
    int? VaultId { get; }

    /// <summary>One store's drawers. Beside a <see cref="VaultId"/> it only narrows: the vault must stand in it.</summary>
    int? StoreId { get; }
}

/// <summary>
/// Which vaults a history read covers — the one answer the history, its valuable picker and its person
/// picker all ask.
/// </summary>
/// <remarks>
/// <para><b>Three scopes, one rule.</b> Asked for a vault by id, the read covers that one, and says
/// "no such vault" or "not yours" the way every single-vault read does (<see cref="VaultAccess.EnsureReadableAsync"/>).
/// Asked for none, it covers <b>the drawers the reader may work</b> — <see cref="VaultAccess.Accessible"/>,
/// so an admin reaches the tenant's lot and a seller their own store's kasa and whatever they are
/// assigned to — narrowed to one store when a store is named. The list never asks "which drawers
/// exist": a handler that forgot the access rule here would hand every seller the run of every
/// branch's till, with nothing in the response to say so.</para>
///
/// <para><b>Drawers only, when no vault is named.</b> A bank account is a vault in the model and not a
/// kasa at the counter, so "every kasa" does not sweep in the tenant's bank balances — what is at the
/// bank has its own screen, which names its account (<see cref="VaultKinds"/>). A read that names the
/// vault has no kind to be wrong about and reaches either.</para>
///
/// <para>Closed drawers are in: their history is why they were closed rather than deleted. A scope with
/// no drawer in it — a store the reader works nothing in — is an empty list, not an error: it is the
/// honest answer to "what happened in the kasas I may read there".</para>
/// </remarks>
internal static class VaultScope
{
    public static async Task<Result<IReadOnlyList<int>>> ResolveAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        IVaultScope scope,
        CancellationToken cancellationToken
    )
    {
        var storeId = scope.StoreId;

        if (scope.VaultId is { } vaultId)
        {
            var readable = await VaultAccess.EnsureReadableAsync(context, user, vaultId, cancellationToken);

            if (readable.IsFailure)
                return Result.Failure<IReadOnlyList<int>>(readable.Error);

            // A store beside a vault only narrows. The screen never sends a store the vault is not in
            // — it clears the vault when the store changes — but the contract says what it would mean.
            var inTheStore =
                storeId is null
                || await context
                    .Vaults.AsNoTracking()
                    .AnyAsync(v => v.Id == vaultId && v.StoreId == storeId, cancellationToken);

            return Result.Success<IReadOnlyList<int>>(inTheStore ? [vaultId] : []);
        }

        var drawers = await context
            .Vaults.AsNoTracking()
            .Accessible(user)
            .Drawers()
            .WhereIf(storeId, v => v.StoreId == storeId!.Value)
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<int>>(drawers);
    }
}
