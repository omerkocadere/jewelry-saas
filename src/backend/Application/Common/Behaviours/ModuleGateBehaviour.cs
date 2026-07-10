using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Checks subscription-module access for requests marked with IRequiresModule. Reads through the cached
/// ISubscriptionStatusService — SubscriptionStatusMiddleware already warms this cache entry on every
/// request, so this gate never costs an extra DB call. When a plan's EnabledModules changes
/// (UpdateSubscriptionPlanCommand), cache invalidation fans out to every affected tenant, so a removed
/// module is enforced right away, no stale window. See docs/SUBSCRIPTION-BILLING-SYSTEM.md § Caching Strategy.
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
        // Needs a TenantId — SuperAdmin requests have none, so they have no plan to check and pass through,
        // same as every other tenant-scoped check in this pipeline.
        if (request is not IRequiresModule moduleRequest || currentUser.TenantId is not { } tenantId)
        {
            return await next(cancellationToken);
        }

        var status = await subscriptionStatus.GetStatusAsync(tenantId, cancellationToken);
        if (!(status.Plan?.EnabledModules ?? TenantModules.None).HasFlag(moduleRequest.RequiredModule))
        {
            return (TResponse)TResponse.CreateFailure(ModuleNotEnabledError(moduleRequest.RequiredModule));
        }

        return await next(cancellationToken);
    }

    /// <summary>
    /// The "not enabled" error for a gated module — one fixed lookup, not something each
    /// <see cref="IRequiresModule"/> command declares itself (every command gating the same module fails
    /// with the same error). Add an entry here when a new module starts gating commands.
    /// </summary>
    private static Error ModuleNotEnabledError(TenantModules module) =>
        module switch
        {
            TenantModules.AiStudio => AiStudioErrors.ModuleNotEnabled,
            TenantModules.Rfid => InventoryStockErrors.ModuleNotEnabled,
            _ => throw new ArgumentOutOfRangeException(
                nameof(module),
                module,
                $"No registered ModuleNotEnabledError for {module} — add one to {nameof(ModuleGateBehaviour<,>)}.{nameof(ModuleNotEnabledError)}."
            ),
        };
}
