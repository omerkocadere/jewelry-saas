using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Refuses a request marked <see cref="ITenantScoped"/> for a caller who stands in no shop, before its
/// handler runs — so a handler behind that marker has a <c>TenantId</c> to read.
/// </summary>
/// <remarks>
/// <para><b>The SuperAdmin is refused with everyone else.</b> A platform admin has no <c>TenantId</c>, and a
/// tenant-scoped handler that met one used to find out for itself: <c>TenantId!.Value</c> threw and the caller
/// read a 500, or the handler carried on with the global tenant filter open to every shop's rows. Role is not
/// what the handler needs; a shop is. An impersonating SuperAdmin carries the shop they stand in and passes
/// like any of its users.</para>
///
/// <para><b>Open only where the request says so.</b> The reports, the product list and its trash, the store
/// pickers answer a platform admin on purpose. Each declares <see cref="IOpenToSuperAdmin"/>, and its handler
/// owns what "no shop" means; a request without the marker is closed without anyone remembering to close it.</para>
/// </remarks>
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
        if (request is not ITenantScoped || currentUser.TenantId.HasValue)
        {
            return await next(cancellationToken);
        }

        // No shop. The one caller still answered is a SuperAdmin, and only by a request that opened itself
        // to one — its handler then owns its isolation: the tenant named on the request, the tenant of the
        // row it was handed, or a read that is the whole platform's on purpose.
        if (currentUser.IsSuperAdmin && request is IOpenToSuperAdmin)
        {
            return await next(cancellationToken);
        }

        return (TResponse)TResponse.CreateFailure(TenantErrors.MissingContext);
    }
}
