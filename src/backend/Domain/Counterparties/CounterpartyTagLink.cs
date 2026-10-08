namespace KuyumSmart.Domain.Counterparties;

/// <summary>Join row putting one tag on one customer.</summary>
/// <remarks>
/// Composite key <c>(CounterpartyId, CounterpartyTagId)</c>, the same shape as
/// <c>InventoryStockParticipant</c>. No <c>TenantId</c> of its own: both ends carry one, so the
/// global filter reaches it through either.
/// </remarks>
public class CounterpartyTagLink
{
    public int CounterpartyId { get; set; }

    public int CounterpartyTagId { get; set; }

    public virtual Counterparty? Counterparty { get; set; }

    public virtual CounterpartyTag? Tag { get; set; }
}
