using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// One line of what the customer took away.
/// </summary>
/// <remarks>
/// <para>A line is either a barcoded <see cref="ProductId"/> or an unbarcoded valuable — never both,
/// never neither. The counter sells both from the same basket: a ring off the shelf and two çeyrek
/// out of the drawer are one sale to the customer, so they are one document here.</para>
///
/// <para><b>The product fields are a snapshot.</b> A fiş from March must still print the weight it
/// was sold at after the product row is edited or trashed, so code, name and weights are copied — the
/// same reason <c>TransferRequestItem</c> copies them.</para>
///
/// <para><b>The line total is derived, never sent.</b> What a jeweler negotiates is the unit price
/// ("çeyreği 10.800'den"), so that is what the operator may overwrite; the total follows from it. A
/// total typed independently would let a line print arithmetic that does not add up.</para>
/// </remarks>
public sealed class SaleDocumentItem : BaseEntity<int>
{
    public int SaleDocumentId { get; private set; }

    /// <summary>Set for a barcoded item; <c>null</c> for a valuable sold out of the drawer.</summary>
    public int? ProductId { get; private set; }

    // ── The valuable, as columns. Null throughout for a product line. ─────────
    public ValuableKind? Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>
    /// The karat of this line's metal — the valuable's for a drawer line, the product's for a
    /// barcoded one. One column because it is one fact; which side filled it is <see cref="ProductId"/>.
    /// </summary>
    public Karat? Purity { get; private set; }

    /// <summary>The valuable sold, or <c>null</c> when this line is a product.</summary>
    public ValuableRef? Asset => Kind is { } kind ? ValuableRef.From(kind, Currency, Purity, GoldCoinId) : null;

    // ── Product snapshot. Null throughout for a valuable line. ────────────────
    public string? ProductCode { get; private set; }
    public string? ProductName { get; private set; }
    public decimal? GrossWeight { get; private set; }
    public decimal? NetWeight { get; private set; }

    /// <summary>Pieces for a coin, grams for metal, and always <c>1</c> for a barcoded product.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>What one unit was sold at. Negotiated — not re-derivable from any rate.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary><see cref="UnitPrice"/> × <see cref="Quantity"/>, in the document's currency.</summary>
    public decimal LineTotal { get; private set; }

    /// <summary>Fine gold leaving on this line, in grams at nominal fineness. Zero for cash.</summary>
    public decimal PureGoldGrams { get; private set; }

    public string? Description { get; private set; }

    private SaleDocumentItem() { }

    /// <summary>A barcoded product off the shelf.</summary>
    public static SaleDocumentItem ForProduct(Product product, decimal unitPrice, decimal pureGoldGrams) =>
        new()
        {
            ProductId = product.Id,
            ProductCode = product.Code,
            ProductName = product.ProductName,
            Purity = product.Purity,
            GrossWeight = product.GrossWeight,
            NetWeight = product.NetWeight,
            // A Product row is one physical piece — there is no quantity to choose.
            Quantity = 1m,
            UnitPrice = Round(unitPrice),
            LineTotal = Round(unitPrice),
            PureGoldGrams = pureGoldGrams,
        };

    /// <summary>An unbarcoded valuable out of the drawer — coins, bullion, or cash given as change.</summary>
    /// <exception cref="ArgumentException"><paramref name="asset"/> does not describe a valuable.</exception>
    public static SaleDocumentItem ForValuable(
        ValuableRef asset,
        decimal quantity,
        decimal unitPrice,
        decimal pureGoldGrams,
        string? description = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        var price = Round(unitPrice);

        return new SaleDocumentItem
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = quantity,
            UnitPrice = price,
            LineTotal = Round(price * quantity),
            PureGoldGrams = pureGoldGrams,
            Description = description,
        };
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
