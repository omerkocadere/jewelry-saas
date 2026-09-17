using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Puts a movement into a drawer: checks the drawer may hold it, finds or opens the balance row it
/// belongs to, applies it, and queues both for the same <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The single writer, so that a movement and the quantity it moved are always one fact. A
/// drawer balance that survives without the movement explaining it is exactly what the ledger
/// promises cannot happen, and it only takes one caller forgetting the second half.</para>
///
/// <para><b>Nothing is valued here.</b> A movement is a quantity; what a fiş line was worth is on the
/// fiş. A reversal is the original's quantity the other way — <see cref="VaultMovement.Reverse"/> —
/// and needs nothing else to land the drawer where it was.</para>
///
/// <para><b>Already-tracked rows come first.</b> One fiş can carry two lira tenders, and a second
/// database lookup would return a fresh untracked row for a balance this unit of work has already
/// changed — EF would then insert a duplicate against the unique index, or apply only the last
/// movement. <c>Local</c> is what keeps a multi-line document adding up.</para>
///
/// <para>A service rather than a static helper because the vault cache has to survive across the calls
/// within one unit of work. Scoped, alongside the <see cref="IApplicationDbContext"/> it writes
/// through.</para>
/// </remarks>
internal sealed class VaultPosting(IApplicationDbContext context)
{
    /// <summary>The vaults this unit of work has posted into, so the kind rule costs no extra read.</summary>
    /// <remarks>
    /// Entities, and safe as entities because this cache is only ever <i>read</i>. A replay's
    /// <c>ChangeTracker.Clear</c> would leave a detached vault here, and a detached entity answers reads
    /// normally; what it cannot do is persist, which nothing asks of it.
    /// </remarks>
    private readonly Dictionary<int, Vault?> _vaults = [];

    /// <summary>
    /// The vault a movement is going into, or <c>null</c> when the tenant has no such vault.
    /// </summary>
    /// <remarks>
    /// <c>Local</c> first, like every other lookup here: every caller has already loaded the vault it
    /// is writing to — through <c>VaultAccess.FindWritableAsync</c>, a settlement-account dictionary,
    /// or a transfer's two ends — so in practice this issues no query at all.
    /// </remarks>
    private async Task<Vault?> VaultOfAsync(int vaultId, CancellationToken cancellationToken)
    {
        if (_vaults.TryGetValue(vaultId, out var cached))
            return cached;

        var vault =
            context.Vaults.Local.FirstOrDefault(v => v.Id == vaultId)
            ?? await context.Vaults.FirstOrDefaultAsync(v => v.Id == vaultId, cancellationToken);

        _vaults[vaultId] = vault;

        return vault;
    }

    /// <summary>Puts one movement into its drawer.</summary>
    /// <returns>
    /// <see cref="VaultErrors.BankHoldsOnlyItsOwnMoney"/> when the vault cannot hold the valuable at
    /// all, and <see cref="VaultErrors.InsufficientQuantity"/> when the drawer does not hold enough to
    /// take the movement out. Both are state conflicts, not validation failures: the request was well
    /// formed, and the second would have worked a minute ago.
    /// </returns>
    public async Task<Result> ApplyAsync(VaultMovement movement, CancellationToken cancellationToken)
    {
        var asset = movement.Asset;

        // A bank account holds only its own money, and that is asked here rather than at each caller:
        // it was written at two of the six posting paths, and the four that forgot it accepted 22-ayar
        // hurda into a Garanti account. VaultBalance keeps a row for every valuable a vault has ever
        // held, so the mistake outlives its correction.
        //
        // Both directions: a departure the account could never have held describes a balance that never
        // existed. CreateVaultTransferCommand still asks the same question up front, because it can see
        // the far end of the transfer and this cannot.
        if (await VaultOfAsync(movement.VaultId, cancellationToken) is { } vault && !vault.Holds(asset))
            return Result.Failure(VaultErrors.BankHoldsOnlyItsOwnMoney);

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
