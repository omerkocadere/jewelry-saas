using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's buying and selling fineness for scrap at a given purity — the shop's margin on
/// metal, expressed as milyem.
/// </summary>
/// <remarks>
/// <para>A jeweler buys 22K scrap at around 890‰ rather than its 916‰ hallmark. That 26‰ gap is
/// where the money is made, and it is shop policy rather than a property of the metal, so it lives
/// per tenant. <see cref="PureMetal"/> keeps booking stock at the hallmark regardless.</para>
///
/// <para>Shaped after <c>TenantCategorySetting</c>: a flat per-tenant override row keyed by what it
/// overrides, with no parent settings entity above it.</para>
/// </remarks>
public class TenantScrapRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Hallmark purity this rate applies to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>Fineness paid when taking metal in. Normally below <see cref="Purity"/>'s hallmark.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Fineness charged when handing metal out. Normally at or above the hallmark.</summary>
    public decimal SellFineness { get; set; }
}
