using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// How much of one valuable a drawer holds.
/// </summary>
/// <remarks>
/// <para>One row per valuable, never netted against another: two çeyrek and 2 g of 22K scrap are not
/// interchangeable, and a row that mixed them is one no count could ever reconcile.</para>
///
/// <para>Kept as a running total rather than summed from movements on every read — a drawer that has
/// been open a year has thousands, and this is read on every counter screen. <see cref="RowVersion"/>
/// is what makes that safe: two sellers on the same drawer at once would otherwise silently lose one
/// of the two movements.</para>
///
/// <para><b>A drawer cannot hold less than nothing.</b> That is the invariant a current account does
/// not have — a customer may owe the tenant or the tenant the customer, but a çeyrek that is not there
/// cannot be handed over. <see cref="TryApply"/> is where it is enforced.</para>
/// </remarks>
public sealed class VaultBalance : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultId { get; private set; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this row counts. Computed from the columns; EF-ignored.</summary>
    /// <remarks>
    /// The unique index is over the four columns, not over <c>AssetKey</c> — the key is a computed
    /// convenience for grouping and payloads, and a persisted copy would be one more thing to keep in
    /// step with the columns that actually constrain the row.
    /// </remarks>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>Never negative. Money, grams or pieces depending on <see cref="Kind"/>.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>
    /// SQL Server <c>rowversion</c> optimistic-concurrency token. Two sellers taking from the same
    /// drawer at once would otherwise both read "5 çeyrek", both write "4", and lose one sale.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    private VaultBalance() { }

    public static VaultBalance Open(int vaultId, ValuableRef asset)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        return new VaultBalance
        {
            VaultId = vaultId,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
        };
    }

    /// <summary>Applies <paramref name="movement"/> to the running total, unless it would go negative.</summary>
    /// <returns>
    /// <c>false</c> when the drawer does not hold enough — the caller turns that into
    /// <see cref="VaultErrors.InsufficientQuantity"/> (409) and the balance is left untouched.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The movement belongs to another drawer or another valuable. Both are programmer errors: they
    /// would corrupt a balance silently, and no seller can act on them.
    /// </exception>
    /// <remarks>
    /// The split is on purpose. "Not enough in the drawer" is an ordinary thing that happens at the
    /// counter and the person standing there can fix it; a movement addressed to the wrong drawer is
    /// a bug, and swallowing it as a refusal would hide it behind a message about stock.
    /// </remarks>
    public bool TryApply(VaultMovement movement)
    {
        if (movement.VaultId != VaultId)
            throw new InvalidOperationException($"Movement belongs to vault {movement.VaultId}, not {VaultId}.");

        if (movement.Asset != Asset)
        {
            throw new InvalidOperationException(
                $"Cannot apply a {movement.Asset.AssetKey} movement to a {Asset.AssetKey} balance."
            );
        }

        var updated = Quantity + movement.Quantity;
        if (updated < 0)
            return false;

        Quantity = updated;
        return true;
    }
}
