namespace KuyumSmart.Domain.Common;

/// <summary>
/// Centralized role constants for the application.
/// </summary>
public static class Roles
{
    /// <summary>
    /// System administrator with full access to all tenants.
    /// Reads across tenants in the platform scope (<c>AcrossTenants()</c>) and impersonates tenants.
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>
    /// Tenant administrator with full access within their tenant.
    /// Can manage all tenant-specific data and users.
    /// </summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>
    /// Store-bound role: can view products within their assigned store.
    /// Cannot create, update, or delete products.
    /// </summary>
    public const string StoreStaff = "StoreStaff";

    /// <summary>
    /// Store-bound role: can view, create, and delete products within their assigned store.
    /// Cannot touch products belonging to a different store.
    /// </summary>
    public const string StockOfficer = "StockOfficer";

    /// <summary>
    /// All available system roles.
    /// </summary>
    public static readonly string[] AllRoles = [SuperAdmin, TenantAdmin, StoreStaff, StockOfficer];
}
