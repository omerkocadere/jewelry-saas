namespace KuyumSmart.Domain.Common;

/// <summary>
/// Interface for entities that belong to a specific tenant.
/// Used for applying global query filters for tenant isolation.
/// </summary>
public interface ITenantEntity
{
    /// <summary>
    /// The tenant identifier this entity belongs to.
    /// </summary>
    int TenantId { get; set; }
}
