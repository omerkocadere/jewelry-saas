namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's margin over the market quote for a minted coin, per side, as a percentage.
/// </summary>
/// <remarks>
/// <para>The provider's bid and ask are a wholesale spread. A shop takes a little more than that:
/// it buys under the bid and sells over the ask, and the two sides are stored apart because a shop
/// widens them by different amounts.</para>
///
/// <para><b>Both sides are non-negative and both widen the spread.</b> The direction is carried by
/// which column it is, never by a sign — a negative margin would mean the shop deliberately trades
/// inside the wholesale spread, which is not a policy anyone sets on purpose and reads as a typo when
/// it happens.</para>
///
/// <para><b>Zero is a working default, not an unconfigured one.</b> A shop that has set nothing
/// prices at exactly what the market quotes — honest, and never accidentally at a loss. The screen
/// says so; inventing a default margin would have the shop charging something it never agreed to.</para>
///
/// <para>Margin is money, never metal: it never moves the coin's fine-gold content.</para>
/// </remarks>
public class TenantCoinMargin : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The coin this margin applies to. Unique per tenant.</summary>
    public int GoldCoinId { get; set; }

    public virtual GoldCoin? GoldCoin { get; set; }

    /// <summary>How far under the provider's bid the shop buys. Non-negative.</summary>
    public decimal BuyMarginPercent { get; set; }

    /// <summary>How far over the provider's ask the shop sells. Non-negative.</summary>
    public decimal SellMarginPercent { get; set; }
}
