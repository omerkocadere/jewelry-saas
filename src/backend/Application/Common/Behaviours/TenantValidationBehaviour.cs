namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Pipeline behavior that validates tenant context for requests marked with ITenantScoped.
/// Ensures that tenant-scoped operations have a valid TenantId before execution.
/// </summary>
/// <typeparam name="TRequest">The request type</typeparam>
/// <typeparam name="TResponse">The response type</typeparam>
public class TenantValidationBehaviour<TRequest, TResponse>(ICurrentUser currentUser)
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
        // Only validate if request implements ITenantScoped
        if (request is not ITenantScoped)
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
            throw new UnauthorizedAccessException(
                "Tenant context is required for this operation. "
                    + $"Request type: {typeof(TRequest).Name}. "
                    + "This indicates a security configuration issue."
            );
        }

        return await next(cancellationToken);
    }
}
