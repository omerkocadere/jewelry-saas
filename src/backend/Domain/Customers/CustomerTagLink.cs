namespace KuyumSmart.Domain.Customers;

/// <summary>Join row putting one tag on one customer.</summary>
/// <remarks>
/// Composite key <c>(CustomerId, CustomerTagId)</c>, the same shape as
/// <c>InventoryStockParticipant</c>. No <c>TenantId</c> of its own: both ends carry one, so the
/// global filter reaches it through either.
/// </remarks>
public class CustomerTagLink
{
    public int CustomerId { get; set; }

    public int CustomerTagId { get; set; }

    public virtual Customer? Customer { get; set; }

    public virtual CustomerTag? Tag { get; set; }
}
