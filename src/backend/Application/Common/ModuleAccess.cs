using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common;

/// <summary>What a tenant is told when its plan lacks the product area an endpoint belongs to.</summary>
public static class ModuleAccess
{
    /// <summary>
    /// The "not in your plan" error for a module — one answer per module, used by the endpoint-group gate. A group that
    /// serves several modules answers with the first one's.
    /// </summary>
    public static Error NotEnabled(TenantModules module) =>
        module.Split() is [var first, _, ..]
            ? NotEnabled(first)
            : module switch
            {
                TenantModules.Core => SubscriptionErrors.CoreModuleNotEnabled,
                TenantModules.Marketplace => MarketplaceErrors.ModuleNotEnabled,
                TenantModules.OrderTracking => OrderTrackingErrors.ModuleNotEnabled,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(module),
                    module,
                    $"No registered not-enabled error for {module} — add one to {nameof(ModuleAccess)}.{nameof(NotEnabled)}."
                ),
            };
}
