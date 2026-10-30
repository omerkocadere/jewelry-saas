namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's three has multipliers for a minted coin — what a piece counts for, what the tenant pays
/// for one and what it charges for one, all in has grams.
/// </summary>
/// <remarks>
/// <para><b>Has grams, not a percentage.</b> A jeweler prices sarrafiye the way a sarraf does: a
/// çeyrek is "1,605 has", bought at 1,585 and sold at 1,625, and the price follows from the day's has
/// altın rate. The percentage margin over a provider's coin quote that used to sit here was a second
/// vocabulary for the same trade — one the tenant never speaks, and one that broke whenever the provider
/// stopped quoting a coin.</para>
///
/// <para><b>Three independent figures, and the gaps between them are where the money is.</b>
/// <see cref="PureGoldGrams"/> is what the drawer and the fiş count the piece as;
/// <see cref="BuyPureGoldGrams"/> and <see cref="SellPureGoldGrams"/> produce the two prices. Buying
/// under the has figure books more metal than was paid for, which is the profit — earned the moment
/// the piece comes in rather than when it leaves.</para>
///
/// <para><b>A missing row is not an unconfigured one.</b> All three then read the catalog's
/// <see cref="GoldCoin.PureGoldGrams"/>: the tenant trades at exactly the market convention, makes no
/// margin, and never accidentally trades at a loss. Inventing a default spread would have the tenant
/// charging something it never agreed to.</para>
///
/// <para>Shaped after <see cref="TenantGoldRate"/>: a flat per-tenant override row keyed by what it
/// overrides, with no parent settings entity above it.</para>
/// </remarks>
public class TenantCoinRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The coin these multipliers apply to. Unique per tenant.</summary>
    public int GoldCoinId { get; set; }

    public virtual GoldCoin? GoldCoin { get; set; }

    /// <summary>Has grams one piece counts for — the drawer's figure and the fiş's.</summary>
    public decimal PureGoldGrams { get; set; }

    /// <summary>Has grams the tenant pays for one piece. Normally below <see cref="PureGoldGrams"/>.</summary>
    public decimal BuyPureGoldGrams { get; set; }

    /// <summary>Has grams the tenant charges for one piece. Normally above <see cref="PureGoldGrams"/>.</summary>
    public decimal SellPureGoldGrams { get; set; }
}
