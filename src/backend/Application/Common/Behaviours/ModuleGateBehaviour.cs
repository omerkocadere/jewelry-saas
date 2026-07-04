using KuyumSmart.Domain.AiStudio.Studio;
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
            return (TResponse)TResponse.CreateFailure(ModuleNotEnabledError(moduleRequest.RequiredModule));
        }

        return await next(cancellationToken);
    }

    /// <summary>
    /// The registered "not enabled" error for a gated module — a fixed 1:1 lookup, not a fact each
    /// <see cref="IRequiresModule"/> command re-declares (every command gating the same module must fail with
    /// the same error, so this is the one place that pairing lives). Add an entry here when a new module starts
    /// gating commands.
    /// </summary>
    private static Error ModuleNotEnabledError(TenantModules module) =>
        module switch
        {
            TenantModules.AiStudio => AiStudioErrors.ModuleNotEnabled,
            _ => throw new ArgumentOutOfRangeException(
                nameof(module),
                module,
                $"No registered ModuleNotEnabledError for {module} — add one to {nameof(ModuleGateBehaviour<,>)}.{nameof(ModuleNotEnabledError)}."
            ),
        };
}
