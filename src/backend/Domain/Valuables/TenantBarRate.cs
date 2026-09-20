using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's hasa dönüşüm çarpanı for bullion at a given hallmark — what the shop counts a gram of
/// bar as.
/// </summary>
/// <remarks>
/// <para><b>One figure, where <see cref="TenantScrapRate"/> and <see cref="TenantCoinRate"/> carry
/// three, and the asymmetry is the market's rather than this model's.</b> A bar is priced off the
/// market's own quote for a bar at that exact hallmark — <c>GRAM_ALTIN</c>, <c>AYAR_22</c>,
/// <c>AYAR_14</c>, <c>GUMUS_TL</c> — so there is no alış or satış çarpanı to set: the two prices are
/// published, not decided. What is still the shop's to decide is what it <i>counts</i> a bar as, and
/// that is this column.</para>
///
/// <para><b>Why it is not simply the hallmark.</b> A stamped gram altın does not change hands at its
/// metal content: the market pays a premium for a certified, resaleable bar, and a shop that books one
/// at 0,995 understates the metal it is holding by that premium — then hands the difference away as
/// invisible profit the first time it sells one. A çeyrek has had its own has çarpanı for exactly this
/// reason since the model was written; the bar was the one instrument left reading its hallmark.</para>
///
/// <para><b>Only four rows can ever exist per tenant</b> —
/// <see cref="KaratFineness.GoldBarKarats"/> (14K, 22K, 24K) and
/// <see cref="KaratFineness.SilverBarKarats"/> (999). A bar exists nowhere else, because nothing else
/// is quoted, so <see cref="Purity"/> alone tells gold from silver and no metal column is needed.</para>
///
/// <para>Shaped after <see cref="TenantScrapRate"/>: a flat per-tenant override row keyed by what it
/// overrides, with no parent settings entity above it. A missing row counts at the hallmark, which is
/// what makes an unconfigured shop earn exactly nothing on a bar rather than a margin nobody set —
/// see <see cref="ValuationRates.BarPureFineness"/>.</para>
/// </remarks>
public class TenantBarRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Hallmark this çarpan applies to. Unique per tenant.</summary>
    public Karat Purity { get; set; }

    /// <summary>
    /// Fineness the shop counts a gram of bar at this hallmark as — the figure a fiş's profit and a
    /// drawer's has total are measured in.
    /// </summary>
    /// <remarks>
    /// <b>Takes no part in any price.</b> <c>ValuationMath.Bullion</c> and
    /// <c>ValuationMath.SilverBullion</c> price a bar off the market's quote for that hallmark and
    /// never read this, exactly as the coin's price reads its alış/satış çarpanı and never its has
    /// çarpanı. One figure books the metal, another one prices it; folding them together is how a
    /// shop's margin becomes gold in a drawer.
    /// </remarks>
    public decimal PureFineness { get; set; }
}
