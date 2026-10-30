using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>One valuable on a transfer, and how much of it.</summary>
/// <remarks>
/// <para>The same four discriminator columns as <see cref="VaultBalance"/> and
/// <see cref="VaultMovement"/>, so a line finds its balance row by <see cref="ValuableRef"/> equality
/// rather than by a string anyone has to keep parsing.</para>
///
/// <para><b>No price.</b> Nothing was sold — the tenant moved its own metal from one of its own drawers
/// to another, and no price was agreed to snapshot. What the line is worth today is the catalog applied
/// to it, the same as every drawer balance, and a stored copy would be a second answer free to drift
/// from the first.</para>
/// </remarks>
public sealed class VaultTransferItem : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultTransferId { get; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this line moves. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>A positive magnitude. Money, grams or pieces depending on <see cref="Kind"/>.</summary>
    public decimal Quantity { get; private set; }

    private VaultTransferItem() { }

    /// <exception cref="ArgumentException">
    /// <paramref name="asset"/> does not describe a valuable — a line claiming 22-karat dollars has no
    /// fine weight and no place in either drawer.
    /// </exception>
    public static VaultTransferItem Create(ValuableRef asset, decimal quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        return new VaultTransferItem
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = quantity,
        };
    }
}
