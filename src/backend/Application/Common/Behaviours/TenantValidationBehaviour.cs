using KuyumSmart.Domain.Tenants;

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
    where TResponse : IOperationResult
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
            return (TResponse)TResponse.CreateFailure(TenantErrors.MissingContext);
        }

        return await next(cancellationToken);
    }
}
