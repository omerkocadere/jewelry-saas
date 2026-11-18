namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The tenant's own spread on a foreign note, in lira: how far under the market's bid it takes a dollar
/// in, and how far over the market's ask it hands one out.
/// </summary>
/// <remarks>
/// <para><b>No row means no spread of the tenant's own</b> — the market's bid and ask and nothing else,
/// the same way a missing scrap row falls back to the hallmark rather than to an invented margin.</para>
///
/// <para><b>Lira, not a percentage.</b> A jeweler says "dolar alış 41,10, satış 41,40" — a figure in
/// kuruş either side of the market, not a share of it.</para>
/// </remarks>
public class TenantCurrencyRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>
    /// <see cref="SettlementUnit.USD"/> or <see cref="SettlementUnit.EUR"/> — the notes the feed quotes
    /// against lira. Unique per tenant.
    /// </summary>
    public SettlementUnit Currency { get; set; }

    /// <summary>Lira taken off the market's bid when the tenant takes the note in.</summary>
    public decimal BuyMargin { get; set; }

    /// <summary>Lira added to the market's ask when the tenant hands the note out.</summary>
    public decimal SellMargin { get; set; }
}
