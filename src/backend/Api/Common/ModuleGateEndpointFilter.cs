using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Common;

/// <summary>
/// Refuses a whole endpoint group to a shop whose plan lacks the group's module (<see cref="IEndpointGroup.RequiredModule"/>).
/// The one module gate in the app: modules are product areas, and an area is a set of endpoint groups — the counter
/// is hundreds of requests, and marking each one would be how one gets forgotten.
/// </summary>
/// <remarks>
/// Reads the cached subscription status (<see cref="ISubscriptionStatusService"/>), so it costs no database round-trip. A request with
/// no shop — a platform admin, an anonymous scan — has no plan to check and is left to the endpoint's own policy.
/// </remarks>
public sealed class ModuleGateEndpointFilter(TenantModules module) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        if (services.GetRequiredService<ICurrentUser>().TenantId is not { } tenantId)
            return await next(context);

        var status = await services
            .GetRequiredService<ISubscriptionStatusService>()
            .GetStatusAsync(tenantId, context.HttpContext.RequestAborted);

        return (status.Plan?.EnabledModules ?? TenantModules.None).HasFlag(module)
            ? await next(context)
            : CustomResults.Problem(Result.Failure(ModuleAccess.NotEnabled(module)));
    }
}
