using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Moves a piece's weight between a drawer's unbarcoded goods and the shelf: out when the piece is
/// labelled, back if the label is undone before it ever existed.
/// </summary>
/// <remarks>
/// <para><b>What keeps "how much is still unlabelled" true.</b> Goods bought by weight sit in a drawer
/// as <see cref="ValuableKind.GoldJewelry"/>. A piece barcoded out of them is the same metal under a
/// new name, so its weight leaves the drawer in the transaction that creates it — otherwise the shop
/// would be counting those grams twice, once on the shelf and once in the drawer, and the first count
/// of the drawer would come up short by every label printed since the delivery.</para>
///
/// <para><b>The net weight, at the piece's own hallmark.</b> That is the weight its has is counted on,
/// so the has the drawer loses is the has the shelf gains. Labour does not move: a drawer carries none
/// (<see cref="VaultMovement"/>), and what the piece is costed at is the card's own işçilik, typed by
/// whoever labels it.</para>
///
/// <para><b>Only the creation is tied to the drawer.</b> A weight corrected on the card afterwards, or
/// a piece later deleted, moves nothing here — those are corrected on the drawer by hand, and a count
/// of the unlabelled goods is what finds them.</para>
/// </remarks>
internal static class UnbarcodedGoods
{
    /// <summary>
    /// Takes <paramref name="product"/>'s weight out of the drawer, as one transaction named by the
    /// piece, and saves it.
    /// </summary>
    /// <returns>
    /// <see cref="ProductErrors.NotEnoughUnbarcodedGoods"/> when the drawer does not hold that much at
    /// the piece's hallmark — the caller's transaction then rolls the piece back with it.
    /// </returns>
    public static async Task<Result> LabelOutAsync(
        IApplicationDbContext context,
        VaultPosting vaultPosting,
        ICurrentUser user,
        Product product,
        int vaultId,
        DateTimeOffset at,
        CancellationToken cancellationToken
    )
    {
        var transaction = await vaultPosting.EnsureTransactionAsync(
            vaultId,
            VaultSourceKind.Product,
            product.Id,
            at,
            cancellationToken
        );

        var movement = VaultMovement.Create(
            transaction,
            ValuableRef.GoldJewelry(product.Purity!.Value),
            product.NetWeight!.Value,
            VaultMovementType.Labelled,
            // The piece's code is the line's description: it is what a jeweler reading the drawer's
            // history has in hand to find the label by.
            new VaultMovementContext(at, user.UserId, user.FullName, product.Code)
        );

        var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);

        if (posted.IsFailure)
        {
            // Said as what it means for the label, not as the drawer's bare "not enough".
            return posted.Error == VaultErrors.InsufficientQuantity
                ? Result.Failure(ProductErrors.NotEnoughUnbarcodedGoods)
                : posted;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else moved this drawer at once and this one lost the race. Retry, do not merge.
            return Result.Failure(VaultErrors.BalanceChanged);
        }

        return Result.Success();
    }

    /// <summary>
    /// Puts back what labelling <paramref name="productId"/> took out — for a piece that is being
    /// removed again because its creation could not be finished.
    /// </summary>
    /// <remarks>
    /// <para>A reversal in the piece's own transaction, not a deletion: the drawer's history keeps the
    /// label and its undo side by side, like every other line that was taken back. Nothing to do for a
    /// piece that was never labelled out of a drawer.</para>
    ///
    /// <para><b>Saves, and lets a concurrency conflict out.</b> The caller runs this in the same
    /// transaction as the piece's removal, and retries the pair: catching the conflict here would let
    /// the piece be removed with its weight still out of the drawer.</para>
    /// </remarks>
    public static async Task PutBackAsync(
        IApplicationDbContext context,
        VaultPosting vaultPosting,
        ICurrentUser user,
        int productId,
        DateTimeOffset at,
        CancellationToken cancellationToken
    )
    {
        var transactions = await context
            .VaultTransactions.Include(t => t.Movements)
            .Where(t => t.SourceKind == VaultSourceKind.Product && t.SourceId == productId)
            .ToListAsync(cancellationToken);

        // Materialised before posting: each reversal joins its transaction's Movements as it is added.
        var originals = transactions.SelectMany(t => t.Movements).ToList();

        // Nothing was labelled out — or it has been put back already, by an attempt the execution
        // strategy is replaying. Asked rather than assumed: a second undo would take the grams out again.
        if (originals.Count == 0 || originals.Any(m => m.MovementType == VaultMovementType.Reversal))
            return;

        var movementContext = new VaultMovementContext(at, user.UserId, user.FullName);

        await vaultPosting.LoadBalancesAsync([.. originals.Select(m => m.VaultId).Distinct()], cancellationToken);

        // Arrivals only, so nothing can refuse them: a drawer always takes back what left it.
        await vaultPosting.ApplyAllAsync(originals.Select(original => original.Reverse(movementContext)), cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
    }
}
