namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's premium over melt for a minted coin, per side, as a percentage.
/// </summary>
/// <remarks>
/// A çeyrek changes hands above the gold in it — the mint's work is worth something. Shops buy under
/// that market price and sell over it, so the two sides are stored apart and either may be negative.
/// The premium is money, never metal: it never moves the coin's fine-gold content.
/// </remarks>
public class TenantCoinPremium : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The coin this premium applies to. Unique per tenant.</summary>
    public int GoldCoinId { get; set; }

    public virtual GoldCoin? GoldCoin { get; set; }

    /// <summary>Percentage applied when taking the coin in. Typically negative — bought under melt.</summary>
    public decimal BuyPremiumPercent { get; set; }

    /// <summary>Percentage applied when handing the coin out. Typically positive — sold over melt.</summary>
    public decimal SellPremiumPercent { get; set; }
}
