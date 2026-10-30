namespace KuyumSmart.Domain.Counterparties;

/// <summary>A label a tenant puts on its own cards — VIP, düzenli, kampanya.</summary>
/// <remarks>
/// Tenant-defined rather than a fixed enum: what is worth marking differs from tenant to tenant, and a
/// tenant that cannot add its own word will use the notes field instead, where nothing can filter on it.
/// </remarks>
public class CounterpartyTag : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Unique within the tenant.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Design-system token name for the chip, so tags read at a glance in a list.</summary>
    public string? Color { get; set; }

    public virtual ICollection<CounterpartyTagLink> Links { get; set; } = [];
}
