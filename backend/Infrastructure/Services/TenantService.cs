using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Service for managing tenant context in a multi-tenant SaaS application.
/// Resolves tenant from:
/// 1. Claims (for regular users) - extracted from JWT token
/// 2. X-Tenant-Id header (for SuperAdmin impersonation)
///
/// SuperAdmin users without X-Tenant-Id header operate in "bypass mode" where TenantId is null,
/// allowing them to access all tenant data.
/// </summary>
internal sealed class TenantService(IHttpContextAccessor httpContextAccessor, ICurrentUser currentUser) : ITenantService
{
    /// <summary>
    /// HTTP header used for SuperAdmin tenant impersonation.
    /// </summary>
    public const string TenantIdHeader = "X-Tenant-Id";

    private int? _impersonatedTenantId;
    private bool _hasImpersonationContext;

    public int? TenantId
    {
        get
        {
            // Priority 1: Impersonation context (set via SetTenantContext or X-Tenant-Id header)
            if (_hasImpersonationContext)
            {
                return _impersonatedTenantId;
            }

            var httpContext = httpContextAccessor.HttpContext;
            if (httpContext == null)
            {
                return null;
            }

            // Priority 2: X-Tenant-Id header (SuperAdmin only)
            if (
                currentUser.IsSuperAdmin && httpContext.Request.Headers.TryGetValue(TenantIdHeader, out var headerValue)
            )
            {
                if (int.TryParse(headerValue.FirstOrDefault(), out var headerTenantId))
                {
                    return headerTenantId;
                }
            }

            // Priority 3: Claims-based tenant ID (regular users)
            var user = httpContext.User;
            return user.GetTenantId();
        }
    }

    public bool HasTenantContext => TenantId.HasValue;

    public void SetTenantContext(int tenantId)
    {
        if (!currentUser.IsSuperAdmin)
        {
            throw new InvalidOperationException("Only SuperAdmin users can impersonate tenants.");
        }

        _impersonatedTenantId = tenantId;
        _hasImpersonationContext = true;
    }

    public void ClearTenantContext()
    {
        _impersonatedTenantId = null;
        _hasImpersonationContext = false;
    }

    public bool HasAccessToTenant(int tenantId)
    {
        // SuperAdmin always has access
        if (currentUser.IsSuperAdmin)
        {
            return true;
        }

        // Regular users can only access their own tenant
        return TenantId == tenantId;
    }
}
