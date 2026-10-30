namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// One tenant's alış milyemi and satış milyemi on a gram of has altın — the has line of its price boards.
/// </summary>
/// <remarks>
/// <para><b>Priced the way everything else on the board is:</b> milyem × the live has rate. A kuyumcu's
/// board heads with "HAS", and the tenant's two figures on it are its own spread on fine gold, never the
/// market's bid and ask — the same rule a bar or a çeyrek follows, so the has line cannot quote a spread
/// the rest of the board does not use.</para>
///
/// <para><b>A quote, not a valuable.</b> Nothing the counter holds is "has": a 24-ayar gram altın is 995 and has
/// its own row (<see cref="TenantGoldRate"/>). So there is no hasa dönüşüm çarpanı here — a gram of has
/// counts as a gram of has — and no drawer or fiş ever reads this row.</para>
///
/// <para><b>At most one row per tenant.</b> A missing row quotes the has rate itself on both sides — see
/// <see cref="ValuationRates.PureGoldPayableFineness"/> — which earns the tenant nothing and is what a board
/// showed before a tenant could set anything.</para>
/// </remarks>
public class TenantPureGoldRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Alış milyemi — what the tenant pays for a gram of has, × the live has rate. At most 1.</summary>
    public decimal BuyFineness { get; set; }

    /// <summary>Satış milyemi — what the tenant charges for a gram of has, × the live has rate. At least 1.</summary>
    public decimal SellFineness { get; set; }
}
