namespace KuyumSmart.Domain.Customers;

/// <summary>A label a shop puts on its own customers — VIP, toptancı, düzenli.</summary>
/// <remarks>
/// Tenant-defined rather than a fixed enum: what is worth marking differs from shop to shop, and a
/// shop that cannot add its own word will use the notes field instead, where nothing can filter on it.
/// </remarks>
public class CustomerTag : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Unique within the tenant.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Design-system token name for the chip, so tags read at a glance in a list.</summary>
    public string? Color { get; set; }

    public virtual ICollection<CustomerTagLink> Links { get; set; } = [];
}
