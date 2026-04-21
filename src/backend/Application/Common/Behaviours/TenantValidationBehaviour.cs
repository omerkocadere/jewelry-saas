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

        var tenantId = currentUser.TenantId;

        // SuperAdmin bypasses the TenantId requirement: they operate across tenants by design.
        // Each handler is responsible for its own SuperAdmin isolation — explicit guards,
        // per-entity TenantId derivation, or EF filter bypass with ID-based boundaries.
        if (!tenantId.HasValue && !currentUser.IsSuperAdmin)
        {
            return (TResponse)TResponse.CreateFailure(TenantErrors.MissingContext);
        }

        return await next(cancellationToken);
    }
}
