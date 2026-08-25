using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Puts a movement into a drawer: finds or opens the balance row it belongs to, applies it, and
/// queues both for the same <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The single writer, so that a movement and the quantity it moved are always one fact. A
/// drawer balance that survives without the movement explaining it is exactly what the ledger
/// promises cannot happen, and it only takes one caller forgetting the second half.</para>
///
/// <para><b>Already-tracked rows come first.</b> One fiş can carry two lira tenders, and a second
/// database lookup would return a fresh untracked row for a balance this unit of work has already
/// changed — EF would then insert a duplicate against the unique index, or apply only the last
/// movement. <c>Local</c> is what keeps a multi-line document adding up.</para>
/// </remarks>
internal static class VaultPosting
{
    /// <returns>
    /// <see cref="VaultErrors.InsufficientQuantity"/> when the drawer does not hold enough to take
    /// the movement out. A state conflict, not a validation failure: the request was well formed and
    /// would have worked a minute ago.
    /// </returns>
    public static async Task<Result> ApplyAsync(
        IApplicationDbContext context,
        VaultMovement movement,
        CancellationToken cancellationToken
    )
    {
        var asset = movement.Asset;

        var balance =
            context.VaultBalances.Local.FirstOrDefault(b => b.VaultId == movement.VaultId && b.Asset == asset)
            ?? await context.VaultBalances.FirstOrDefaultAsync(
                b =>
                    b.VaultId == movement.VaultId
                    && b.Kind == asset.Kind
                    && b.Currency == asset.Currency
                    && b.Purity == asset.Purity
                    && b.GoldCoinId == asset.GoldCoinId,
                cancellationToken
            );

        if (balance is null)
        {
            balance = VaultBalance.Open(movement.VaultId, asset);
            context.VaultBalances.Add(balance);
        }

        if (!balance.TryApply(movement))
            return Result.Failure(VaultErrors.InsufficientQuantity);

        context.VaultMovements.Add(movement);
        return Result.Success();
    }
}
