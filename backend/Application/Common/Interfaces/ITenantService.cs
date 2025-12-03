namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Service for managing tenant context in a multi-tenant SaaS application.
/// Provides tenant resolution from claims, headers, and impersonation support for SuperAdmin.
/// </summary>
public interface ITenantService
{
    /// <summary>
    /// The current tenant ID.
    /// Returns null for SuperAdmin users who haven't set an impersonation context,
    /// which allows them to bypass tenant filters and access all data.
    /// </summary>
    int? TenantId { get; }

    /// <summary>
    /// Whether there is an active tenant context (either from claims or impersonation).
    /// Returns true if TenantId has a value.
    /// </summary>
    bool HasTenantContext { get; }

    /// <summary>
    /// Sets the tenant context for impersonation (SuperAdmin only).
    /// This allows SuperAdmin to operate within a specific tenant's context.
    /// </summary>
    /// <param name="tenantId">The tenant ID to impersonate.</param>
    void SetTenantContext(int tenantId);

    /// <summary>
    /// Clears any impersonation context, returning to default behavior.
    /// For SuperAdmin, this means bypass mode (null TenantId).
    /// For regular users, this has no effect.
    /// </summary>
    void ClearTenantContext();

    /// <summary>
    /// Validates that the current user has access to the specified tenant.
    /// SuperAdmin always has access; regular users only have access to their own tenant.
    /// </summary>
    /// <param name="tenantId">The tenant ID to validate access for.</param>
    /// <returns>True if access is allowed, false otherwise.</returns>
    bool HasAccessToTenant(int tenantId);
}
