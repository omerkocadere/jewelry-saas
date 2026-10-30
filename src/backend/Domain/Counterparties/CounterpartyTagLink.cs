namespace KuyumSmart.Domain.Counterparties;

/// <summary>Join row putting one tag on one customer.</summary>
/// <remarks>
/// Composite key <c>(CounterpartyId, CounterpartyTagId)</c>, the same shape as
/// <c>InventoryStockParticipant</c>. Its tenant is the customer's, and the tag's: the database holds it to both.
/// </remarks>
public class CounterpartyTagLink : ITenantEntity
{
    /// <summary>The tenant of the customer and of the tag, held to both by the database.</summary>
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public int CounterpartyTagId { get; set; }

    public virtual Counterparty? Counterparty { get; set; }

    public virtual CounterpartyTag? Tag { get; set; }
}
