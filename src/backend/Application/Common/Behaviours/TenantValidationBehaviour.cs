using KuyumSmart.Application.Common.Exceptions;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Pipeline behavior that validates tenant context for requests marked with ITenantScoped.
/// Ensures that tenant-scoped operations have a valid TenantId before execution.
/// </summary>
/// <typeparam name="TRequest">The request type</typeparam>
/// <typeparam name="TResponse">The response type</typeparam>
public sealed class TenantValidationBehaviour<TRequest, TResponse>(ICurrentUser currentUser)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : class
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        // Only validate tenant-scoped requests; SuperAdmin operates across all tenants.
        if (request is not ITenantScoped || currentUser.IsSuperAdmin)
        {
            return await next(cancellationToken);
        }

        // Get current tenant ID
        var tenantId = currentUser.TenantId;

        // Validate tenant context exists
        // This is an exceptional case - tenant-scoped operation without tenant context
        // Should never happen in normal flow (auth should set TenantId)
        if (!tenantId.HasValue)
        {
            // HTTP 403 Forbidden — the user is authenticated but lacks tenant context (authorization failure).
            // UnauthorizedAccessException maps to 401; ForbiddenAccessException correctly maps to 403.
            // GlobalExceptionHandler logs all exceptions with path + traceId; no need to log here.
            throw new ForbiddenAccessException("Tenant context is required for this operation.");
        }

        return await next(cancellationToken);
    }
}
