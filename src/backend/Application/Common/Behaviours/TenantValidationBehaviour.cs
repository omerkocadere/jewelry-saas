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
        if (request is not ITenantScoped)
        {
            return await next(cancellationToken);
        }

        // SuperAdmin must impersonate a tenant to perform tenant-scoped operations.
        // Bypassing this check would break TenantId!.Value guarantees in handlers
        // and risk cross-tenant data leaks via EF Core query filters.
        var tenantId = currentUser.TenantId;

        if (!tenantId.HasValue)
        {
            return (TResponse)TResponse.CreateFailure(TenantErrors.MissingContext);
        }

        return await next(cancellationToken);
    }
}
