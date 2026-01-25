namespace KuyumSmart.Domain.Common;

/// <summary>
/// Centralized role constants for the application.
/// </summary>
public static class Roles
{
    /// <summary>
    /// System administrator with full access to all tenants.
    /// Can bypass tenant filters and impersonate tenants.
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>
    /// Tenant administrator with full access within their tenant.
    /// Can manage all tenant-specific data and users.
    /// </summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>
    /// Default role for registered users within a tenant.
    /// </summary>
    public const string TenantStaff = "TenantStaff";

    // ============================================================
    // Phase 2: Tenant-Scoped Roles (Future Implementation)
    // ============================================================
    // These roles will be implemented with a UserTenantRole junction table
    // to support per-tenant role assignments.
    //
    // public const string TenantOwner = "TenantOwner";
    // public const string TenantManager = "TenantManager";
    // public const string TenantStaff = "TenantStaff";

    /// <summary>
    /// All available system roles.
    /// </summary>
    public static readonly string[] AllRoles = [SuperAdmin, TenantAdmin, TenantStaff];
}
