using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's alış milyemi, satış milyemi and hasa dönüşüm çarpanı for bullion at a given hallmark.
/// </summary>
/// <remarks>
/// <para><b>The same three figures <see cref="TenantScrapRate"/> carries, and priced the same way:</b> a
/// gram of bar costs its milyem × the live has rate of its metal. A bar used to be priced off the
/// market's own bar quote (<c>KULCEALTIN</c>, <c>AYAR22</c>, <c>AYAR14</c>, <c>GUMTRY</c>) with no figure
/// of the shop's in the price; the shop trades bars against the live has kur like everything else it
/// holds, and its spread on a bar is its own to set.</para>
///
/// <para><b>Why the çarpan is not simply the hallmark.</b> A stamped gram altın does not change hands at
/// its metal content: the market pays a premium for a certified, resaleable bar, and a shop that books
/// one at 0,995 understates the metal it is holding by that premium. The same premium is why all three
/// figures may pass 1 — see <c>ValidationLimits.MaxFineConversion</c>.</para>
///
/// <para><b>Only four rows can ever exist per tenant</b> —
/// <see cref="KaratFineness.GoldBarKarats"/> (14K, 22K, 24K) and
/// <see cref="KaratFineness.SilverBarKarats"/> (999). <see cref="Purity"/> alone tells gold from silver,
/// so no metal column is needed.</para>
///
/// <para>A missing row prices and counts at the hallmark, which is what makes an unconfigured shop earn
/// exactly nothing on a bar rather than a margin nobody set — see
/// <see cref="ValuationRates.BarPayableFineness"/>.</para>
/// </remarks>
public class TenantBarRate : BaseAuditableEntity<int>, ITenantEntity, IFinenessRate
{
    public int TenantId { get; set; }

    /// <summary>Hallmark these figures apply to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>Alış milyemi — what the shop pays for a gram of bar, × the live has rate.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Satış milyemi — what the shop charges for a gram of bar, × the live has rate.</summary>
    public decimal SellFineness { get; set; }

    /// <summary>
    /// Hasa dönüşüm çarpanı — what the shop counts a gram of bar at this hallmark as, the figure a fiş's
    /// profit and a drawer's has total are measured in. Takes no part in the price.
    /// </summary>
    public decimal PureFineness { get; set; }
}
