using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's three milyem figures for gold at one karat — what the tenant pays for a gram, what it charges
/// for one, and what it counts one as.
/// </summary>
/// <remarks>
/// <para><b>One row per ayar, and nothing else about gold.</b> A customer's old chain and the gram altın on the
/// shelf are the same metal at different karats, so they share this row: the 24K row <i>is</i> gram altın. There
/// is no separate hurda sheet and no separate bar sheet to disagree about the same ten grams.</para>
///
/// <para>A jeweler buys 22K at around 890‰ rather than its 916‰ hallmark. That 26‰ gap is where the money
/// is made, and it is tenant policy rather than a property of the metal, so it lives per tenant.
/// <see cref="PureMetal"/> keeps booking stock at the hallmark regardless.</para>
///
/// <para><b>Satış is a price, and not every karat is sold by the gram.</b> The counter hands gold out at 24 ayar
/// only (<see cref="KaratFineness.GramGoldKarat"/>); at any other karat the satış is the figure a board shows
/// beside the alış, the way a market board does, and no fiş reads it. A tenant that sets nothing shows the
/// hallmark, which earns it nothing.</para>
///
/// <para>Shaped after <c>TenantCategorySetting</c>: a flat per-tenant override row keyed by what it
/// overrides, with no parent settings entity above it.</para>
/// </remarks>
public class TenantGoldRate : BaseAuditableEntity<int>, ITenantEntity, IFinenessRate
{
    public int TenantId { get; set; }

    /// <summary>The karat these figures apply to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>Fineness paid when taking gold in. Normally below <see cref="Purity"/>'s hallmark.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Fineness charged when handing gold out, or shown as the board's satış. Not under the hallmark.</summary>
    public decimal SellFineness { get; set; }

    /// <summary>
    /// Fineness the tenant counts a gram of this gold as — the has milyemi a fiş's profit is measured in.
    /// </summary>
    /// <remarks>
    /// <para><b>Separate from the two prices, and that separation is the whole point.</b> A fiş earns
    /// the has difference between what came in and what went out, so the figure the trade is
    /// <i>counted</i> at decides the profit while the buy and sell milyem only decide the money. A tenant
    /// that buys 22K at 890 and counts it at 900 books its margin the moment the chain crosses the
    /// counter.</para>
    ///
    /// <para>Defaults to the hallmark when the tenant has set no row — see <see cref="ValuationRates"/>
    /// — which makes a purchase at the hallmark earn exactly nothing rather than a number nobody chose.</para>
    /// </remarks>
    public decimal PureFineness { get; set; }
}
