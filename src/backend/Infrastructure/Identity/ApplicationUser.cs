using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Custom user entity extending IdentityUser with additional properties.
/// Uses int as the primary key type for consistency with existing database schema.
/// Implements IUser to allow Domain entities to reference users without Identity dependency.
/// Implements IMayBelongToTenant for optional tenant association (SuperAdmin has null TenantId).
/// <para>
/// Soft delete arrives through <c>IUser</c>, which extends <c>ISoftDeletable</c> — listing it here as
/// well would be redundant (S1939). The <c>SoftDelete</c> query filter is still applied by convention:
/// <c>QueryFilterConventions</c> tests the CLR type, and this class satisfies <c>ISoftDeletable</c>
/// either way.
/// </para>
/// </summary>
public class ApplicationUser : IdentityUser<int>, IUser, IMayBelongToTenant, IAuditableEntity
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>
    /// User's explicitly chosen display language (BCP47 code, e.g. "tr-TR", "en-US").
    /// <c>null</c> means the user has not made a choice — Phase 7 falls back to browser
    /// <c>Accept-Language</c> header, then to <see cref="LanguageCodes.Default"/> (English).
    /// </summary>
    public string? PreferredLanguage { get; set; }

    // ============================================================
    // Tenant Relationship
    // ============================================================

    /// <summary>
    /// The tenant this user belongs to.
    /// Null for SuperAdmin users who have access to all tenants.
    /// </summary>
    public int? TenantId { get; set; }
    public virtual Tenant? Tenant { get; set; }

    /// <summary>
    /// The store this user is bound to. Only applies to StoreStaff and StockOfficer roles.
    /// Null for TenantAdmin (tenant-wide access) and SuperAdmin.
    /// </summary>
    public int? StoreId { get; set; }

    // ============================================================
    // Navigation properties for roles (to avoid N+1 queries)
    // ============================================================

    /// <summary>
    /// Navigation property for user roles.
    /// Use with Include(u => u.UserRoles).ThenInclude(ur => ur.Role) to avoid N+1 queries.
    /// </summary>
    public virtual ICollection<IdentityUserRole<int>> UserRoles { get; set; } = [];

    // ============================================================
    // Audit properties
    // ============================================================

    public DateTimeOffset Created { get; set; }
    public int? CreatedBy { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public int? LastModifiedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public int? DeletedBy { get; set; }

    // ============================================================
    // Concurrent session control
    // ============================================================

    /// <summary>
    /// Monotonically-increasing counter incremented on every successful login.
    /// Stored as a claim ("sv") inside the auth cookie; on each SecurityStamp
    /// re-validation cycle the cookie value is compared to the DB value.
    /// A mismatch means a newer login occurred on another device → session is rejected.
    /// </summary>
    public long SessionVersion { get; set; }
}
