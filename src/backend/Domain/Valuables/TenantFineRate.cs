using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The tenant's own has fiyatı for one day — what it says a gram of fine metal is worth today.
/// </summary>
/// <remarks>
/// <para><b>The trade's own practice.</b> A kuyumcu says "bugün has 7.000" in the morning and counts
/// what the tenant holds against that figure all day. <b>It prices nothing and it seals no fiş</b>: the
/// counter buys, sells and closes every document at the market's rate, so a fiş's label, its floor, the
/// has of its money and its profit all work off one number. What this figure counts is stock — the has
/// value of the cash in a drawer on the Kasa card, on Varlıklarım and in a transfer — so that the
/// 100.000 ₺ in the till is one amount of has all day and is not re-read with every tick of the
/// market.</para>
///
/// <para><b>In force on <see cref="Day"/> only.</b> A figure left over from yesterday would count today's
/// drawer at yesterday's price — ₺11.050 in the till read as 1,842 g where today's rate says 1,625 —
/// with nothing on the screen saying so. So a row counts only on the tenant day it was set for (see
/// <c>TimeProviderExtensions.GetTenantToday</c>); the next morning it simply stops counting and the has
/// is measured at the feed until the owner sets the new day's figure. No sweep deletes it: an
/// out-of-date row is read as no row, which is the whole of the rule.</para>
///
/// <para><b>Per metal and per currency, because a rate is a fact about exactly one pair.</b> Dollars in
/// a drawer are counted at the dollar's own has rate, and has gümüş is a different number again. One
/// row per pair, and the pairs the tenant leaves unset keep reading the feed.</para>
///
/// <para>Shaped after <see cref="TenantGoldRate"/>: a flat per-tenant row keyed by what it overrides,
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
    /// be zero is a row that should not exist, and clearing it is how the tenant goes back to the feed.
    /// </summary>
    public decimal GramPrice { get; set; }

    /// <summary>
    /// The tenant day this figure is for. Set to today on every save that writes a figure, so re-entering
    /// yesterday's number is still a figure for today.
    /// </summary>
    public DateOnly Day { get; set; }
}
