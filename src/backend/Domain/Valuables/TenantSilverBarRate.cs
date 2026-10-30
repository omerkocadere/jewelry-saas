using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's alış milyemi, satış milyemi and hasa dönüşüm çarpanı for the silver bar (gümüş külçe).
/// </summary>
/// <remarks>
/// <para><b>The same three figures <see cref="TenantGoldRate"/> carries, and priced the same way:</b> a gram of
/// bar costs its milyem × the live has rate of its metal. A silver bar used to be priced off the market's
/// own quote (<c>GUMTRY</c>) with no figure of the tenant's in the price; the tenant trades it against the live
/// has kur like everything else it holds, and its spread on a bar is its own to set.</para>
///
/// <para><b>Why the çarpan is not simply the hallmark.</b> A stamped bar does not change hands at its metal
/// content: the market pays a premium for a certified, resaleable piece, and a tenant that books one at its
/// hallmark understates the metal it is holding by that premium. The same premium is why all three figures may
/// pass 1 — see <c>ValidationLimits.MaxFineConversion</c>. Gold has no such row: gram altın is the 24K row of
/// <see cref="TenantGoldRate"/>.</para>
///
/// <para><b>One row at most per tenant</b> — <see cref="KaratFineness.SilverBarKarats"/> is 999 alone, so
/// <see cref="Purity"/> is kept only so the row is keyed the way every other is.</para>
///
/// <para>A missing row prices and counts at the hallmark, which is what makes an unconfigured tenant earn
/// exactly nothing on a bar rather than a margin nobody set — see
/// <see cref="ValuationRates.PayableFineness"/>.</para>
/// </remarks>
public class TenantSilverBarRate : BaseAuditableEntity<int>, ITenantEntity, IFinenessRate
{
    public int TenantId { get; set; }

    /// <summary>Hallmark these figures apply to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>Alış milyemi — what the tenant pays for a gram of bar, × the live has rate.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Satış milyemi — what the tenant charges for a gram of bar, × the live has rate.</summary>
    public decimal SellFineness { get; set; }

    /// <summary>
    /// Hasa dönüşüm çarpanı — what the tenant counts a gram of bar as, the figure a fiş's profit and a
    /// drawer's has total are measured in. Takes no part in the price.
    /// </summary>
    public decimal PureFineness { get; set; }
}
