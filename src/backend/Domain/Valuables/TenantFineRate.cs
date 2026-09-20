using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The shop's own has fiyatı — what it says a gram of fine metal is worth, in force until it says
/// otherwise.
/// </summary>
/// <remarks>
/// <para><b>The trade's own practice, and the one figure on the board that is a price.</b> A kuyumcu
/// quotes "bugün has 7.000" in the morning and works off it all day; the feed is a convenience, not the
/// authority they trade against. A row here wins over the feed for its metal and currency — see
/// <see cref="PureGoldRateSource.Shop"/> for why that beats the counter-typed rate, which only fills
/// the feed's silence.</para>
///
/// <para><b>What it buys is a shop that never stops computing.</b> Without it a silent feed leaves
/// every fiş's profit "hesaplanmadı", and there is no way at all to type a has gümüş rate — so a silver
/// fiş rung up during an outage could never report what it earned. A shop that has set its own figures
/// is independent of the feed entirely.</para>
///
/// <para><b>What it costs is that it can go stale, and the model answers that rather than preventing
/// it.</b> An expiry would mean a chore every morning for a shop that only wanted to set a figure once.
/// So instead: the row is dated (<see cref="BaseAuditableEntity{T}.LastModified"/>, and who set it),
/// every screen printing a rate from this source prints that date beside it, the settings screen shows
/// the feed's own figure next to it for comparison, and clearing the row is one action. A figure that
/// says how old it is cannot mislead the way an undated constant does.</para>
///
/// <para><b>Per metal and per currency, because a rate is a fact about exactly one pair.</b> A dollar
/// tender inside a lira fiş converts at the dollar's own has rate, and has gümüş is a different number
/// again. One row per pair, and the pairs the shop leaves unset keep reading the feed.</para>
///
/// <para>Shaped after <see cref="TenantScrapRate"/>: a flat per-tenant row keyed by what it overrides,
/// with no parent settings entity above it.</para>
/// </remarks>
public class TenantFineRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Which register this price is for. Unique per tenant together with <see cref="Currency"/>.</summary>
    public FineMetal Metal { get; set; }

    /// <summary>The money the price is quoted in.</summary>
    public DisplayCurrency Currency { get; set; }

    /// <summary>
    /// Price of one gram of fine metal, in <see cref="Currency"/>. Always above zero — a row that would
    /// be zero is a row that should not exist, and clearing it is how the shop goes back to the feed.
    /// </summary>
    public decimal GramPrice { get; set; }
}
