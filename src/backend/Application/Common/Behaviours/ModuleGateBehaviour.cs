using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Pipeline behavior that validates subscription-module access for requests marked with IRequiresModule.
/// Reads through the cached ISubscriptionStatusService — SubscriptionStatusMiddleware already warms this
/// same cache entry on every request, so this gate never costs an extra DB round-trip. Caveat: editing a
/// plan's own EnabledModules directly (UpdateSubscriptionPlanCommand) does not invalidate this cache, so a
/// module removed that way can stay enforceable as enabled for up to 24h — see
/// docs/SUBSCRIPTION-BILLING-SYSTEM.md § Caching Strategy.
/// </summary>
/// <typeparam name="TRequest">The request type</typeparam>
/// <typeparam name="TResponse">The response type</typeparam>
public sealed class ModuleGateBehaviour<TRequest, TResponse>(
    ICurrentUser currentUser,
    ISubscriptionStatusService subscriptionStatus
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        // Requires a resolved TenantId — SuperAdmin requests (no TenantId) carry no plan to gate against,
        // so they pass through untouched, same as every other tenant-scoped concern in this pipeline.
        if (request is not IRequiresModule moduleRequest || currentUser.TenantId is not { } tenantId)
        {
            return await next(cancellationToken);
        }

        var status = await subscriptionStatus.GetStatusAsync(tenantId, cancellationToken);
        if (!(status.Plan?.EnabledModules ?? TenantModules.None).HasFlag(moduleRequest.RequiredModule))
        {
            return (TResponse)TResponse.CreateFailure(moduleRequest.ModuleNotEnabledError);
        }

        return await next(cancellationToken);
    }
}
