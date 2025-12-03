namespace KuyumSmart.Domain.Common;

/// <summary>
/// Interface for entities that may optionally belong to a tenant.
/// Used for entities where TenantId is nullable (e.g., SuperAdmin users).
/// </summary>
public interface IMayBelongToTenant
{
    /// <summary>
    /// The tenant identifier this entity may belong to.
    /// Null indicates the entity is not bound to a specific tenant (e.g., SuperAdmin).
    /// </summary>
    int? TenantId { get; set; }
}
