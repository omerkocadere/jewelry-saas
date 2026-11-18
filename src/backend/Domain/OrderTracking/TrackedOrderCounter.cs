namespace KuyumSmart.Domain.OrderTracking;

/// <summary>The per-tenant order-number sequence, bumped by one <c>MERGE … WITH (HOLDLOCK)</c> like the fiş counter.</summary>
public sealed class TrackedOrderCounter : ITenantEntity
{
    public int TenantId { get; set; }

    public int LastNumber { get; set; }
}
