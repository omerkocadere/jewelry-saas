using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's three milyem figures for scrap at a given purity — what the shop counts a gram as,
/// what it pays for one and what it charges for one.
/// </summary>
/// <remarks>
/// <para>A jeweler buys 22K scrap at around 890‰ rather than its 916‰ hallmark. That 26‰ gap is
/// where the money is made, and it is shop policy rather than a property of the metal, so it lives
/// per tenant. <see cref="PureMetal"/> keeps booking stock at the hallmark regardless.</para>
///
/// <para>Shaped after <c>TenantCategorySetting</c>: a flat per-tenant override row keyed by what it
/// overrides, with no parent settings entity above it.</para>
/// </remarks>
public class TenantScrapRate : BaseAuditableEntity<int>, ITenantEntity, IFinenessRate
{
    public int TenantId { get; set; }

    /// <summary>Hallmark purity this rate applies to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>Fineness paid when taking metal in. Normally below <see cref="Purity"/>'s hallmark.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Fineness charged when handing metal out. Normally at or above the hallmark.</summary>
    public decimal SellFineness { get; set; }

    /// <summary>
    /// Fineness the shop counts a gram of this scrap as — the has milyemi a fiş's profit is measured in.
    /// </summary>
    /// <remarks>
    /// <para><b>Separate from the two prices, and that separation is the whole point.</b> A fiş earns
    /// the has difference between what came in and what went out, so the figure the trade is
    /// <i>counted</i> at decides the profit while the buy and sell milyem only decide the money. A shop
    /// that buys 22K at 890 and counts it at 900 books its margin the moment the chain crosses the
    /// counter.</para>
    ///
    /// <para>Defaults to the hallmark when the tenant has set no row — see <see cref="ValuationRates"/>
    /// — which makes a purchase at the hallmark earn exactly nothing rather than a number nobody chose.</para>
    /// </remarks>
    public decimal PureFineness { get; set; }
}
