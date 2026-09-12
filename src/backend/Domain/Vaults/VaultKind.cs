namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What sort of place a <see cref="Vault"/> is — the two differ in where they sit and what they can
/// hold, and in nothing else.
/// </summary>
/// <remarks>
/// <para><b>One entity, because cost is already indifferent to it.</b> <c>VaultAssetPosition</c> is
/// keyed by tenant and valuable with no vault in its key: quantity lives in a place, cost belongs to
/// the shop. A lira at the bank and a lira in the çekmece are the same <c>CASH:TRY</c> and share one
/// carrying cost, which is the whole reason money at a bank can be a holding at all rather than a
/// second ledger nobody reconciles. Everything the drawer machinery does — the seal, the never-negative
/// balance, the movement history, transfers, counts — applies unchanged.</para>
///
/// <para><b>What the kind decides.</b> A drawer sits in a store and holds anything a counter trades;
/// a bank account sits in no store and holds only money, in its own currency. Both rules are enforced
/// by <see cref="Vault"/> itself rather than by whichever handler happens to be writing.</para>
/// </remarks>
public enum VaultKind
{
    /// <summary>A kasa, depo or çekmece: somewhere in a store that a person can open and count.</summary>
    Drawer = 1,

    /// <summary>
    /// An account at a bank — where a card settles and a havale lands.
    /// </summary>
    /// <remarks>
    /// Reconciled against a statement rather than counted, which is the same operation:
    /// <c>VaultCount</c> takes what the shop says is there and writes the difference.
    /// </remarks>
    Bank = 2,
}
