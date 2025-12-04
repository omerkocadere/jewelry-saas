using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using Microsoft.AspNetCore.Identity;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Custom user entity extending IdentityUser with additional properties.
/// Uses int as the primary key type for consistency with existing database schema.
/// Implements IUser to allow Domain entities to reference users without Identity dependency.
/// Implements IMayBelongToTenant for optional tenant association (SuperAdmin has null TenantId).
/// </summary>
public class ApplicationUser : IdentityUser<int>, IUser, IMayBelongToTenant, ISoftDeletable, IAuditableEntity
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public DateTimeOffset? LastLoginAt { get; set; }

    // ============================================================
    // Tenant Relationship
    // ============================================================

    /// <summary>
    /// The tenant this user belongs to.
    /// Null for SuperAdmin users who have access to all tenants.
    /// </summary>
    public int? TenantId { get; set; }

    /// <summary>
    /// Navigation property to the tenant.
    /// </summary>
    public virtual Tenant? Tenant { get; set; }

    // ============================================================
    // Audit properties (manual implementation, not interface)
    // ============================================================

    public DateTimeOffset Created { get; set; }
    public int? CreatedBy { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public int? LastModifiedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public int? DeletedBy { get; set; }
}
