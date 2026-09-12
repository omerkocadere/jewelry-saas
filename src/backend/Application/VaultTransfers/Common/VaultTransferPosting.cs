using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>
/// Writes one leg of a transfer into a drawer.
/// </summary>
/// <remarks>
/// <para>Three legs, one implementation. The alternative — a create handler, an approve handler and a
/// reject handler each building their own movements — is three places for the direction to be got
/// wrong, and a wrong direction here does not fail: it produces a drawer balance that is a perfectly
/// valid number and wrong, which the next morning's count is the first thing to notice.</para>
///
/// <para><b>A refused transfer comes back as a <see cref="VaultMovementType.Reversal"/>, not a
/// <see cref="VaultMovementType.TransferIn"/>.</b> The value never arrived anywhere, and crediting the
/// source drawer with receiving it would put a transfer's worth of metal on the day's incoming total
/// that no drawer ever sent.</para>
/// </remarks>
internal static class VaultTransferPosting
{
    internal enum Leg
    {
        /// <summary>Leaves the source. Written when the transfer is created, whatever the mode.</summary>
        OutOfSource,

        /// <summary>Lands in the target. Written when it is accepted — or at once, under a mode that needs no approval.</summary>
        IntoTarget,

        /// <summary>Returns to the source, because it was refused or taken back.</summary>
        BackToSource,
    }

    /// <returns>
    /// <see cref="VaultErrors.InsufficientQuantity"/> when the source drawer no longer holds enough.
    /// That is an ordinary state at the counter — a seller spent the cash between starting the
    /// transfer and someone accepting it — and it is a 409, not a bad request.
    /// </returns>
    /// <param name="vaultPosting">
    /// The drawer's single writer, threaded through rather than resolved here: this stays a static
    /// orchestration of three legs, and the one thing it must not do is find a second way into a
    /// drawer.
    /// </param>
    public static async Task<Result> PostAsync(
        IApplicationDbContext context,
        VaultPosting vaultPosting,
        VaultTransfer transfer,
        ICurrentUser actor,
        Leg leg,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var (vaultId, movementType, direction) = leg switch
        {
            Leg.OutOfSource => (transfer.SourceVaultId, VaultMovementType.TransferOut, (VaultDirection?)null),
            Leg.IntoTarget => (transfer.TargetVaultId, VaultMovementType.TransferIn, null),
            _ => (transfer.SourceVaultId, VaultMovementType.Reversal, VaultDirection.In),
        };

        var movementContext = new VaultMovementContext(
            occurredAt,
            actor.UserId,
            // Snapshotted, not joined: the drawer's history has to keep reading correctly after the
            // seller leaves and their user row is soft-deleted.
            actor.FullName,
            VaultSourceKind.VaultTransfer,
            transfer.Id,
            Description: transfer.Description
        );

        // The drawer's balances, tracked and in one query, so VaultPosting's Local lookup hits for
        // every item below. Left out, each distinct valuable on the transfer costs its own round trip
        // while the transaction holds locks the other leg is waiting on.
        await context.VaultBalances.Where(b => b.VaultId == vaultId).LoadAsync(cancellationToken);
        // The tenant's position rows go with them, and for the same reason: VaultPositions.ForAsync
        // reads Local first, so without this each distinct valuable costs a second seek of its own —
        // the one table the preloads had been leaving out. One row per valuable per tenant, so the
        // whole set is a few dozen rows.
        await context.VaultAssetPositions.LoadAsync(cancellationToken);


        foreach (var item in transfer.Items)
        {
            var movement = VaultMovement.Create(
                vaultId,
                item.Asset,
                item.Quantity,
                movementType,
                movementContext,
                direction
            );

            var posted = await vaultPosting.ApplyAsync(movement, MovementBasis.Market, cancellationToken);
            if (posted.IsFailure)
                return posted;
        }

        return Result.Success();
    }
}
