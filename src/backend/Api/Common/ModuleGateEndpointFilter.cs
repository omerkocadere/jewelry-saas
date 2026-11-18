using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Authorization;

namespace KuyumSmart.Api.Common;

/// <summary>
/// Refuses a whole endpoint group to a tenant whose plan lacks the group's module (<see cref="IEndpointGroup.RequiredModule"/>).
/// The one module gate in the app: modules are product areas, and an area is a set of endpoint groups — the counter
/// is hundreds of requests, and marking each one would be how one gets forgotten.
/// </summary>
/// <remarks>
/// <para>Reads the cached subscription status (<see cref="ISubscriptionStatusService"/>), so it costs no database
/// round-trip, and asks it the one question the menu asks too (<see cref="SubscriptionStatusDto.EffectiveModules"/>):
/// the plan's modules, a VIP tenant's too. A request with no tenant — a platform admin, an anonymous scan — has no
/// plan to check and is left to the endpoint's own policy.</para>
/// <para><b>A group may serve more than one module</b> (<c>Marketplace | OrderTracking</c> for the ikas connection both
/// use): it opens to a tenant whose plan has any of them.</para>
/// <para>So is an endpoint open to anyone (<see cref="IAllowAnonymous"/>), such as a product's public QR page: it answers
/// a stranger with no session, so refusing a signed-in caller for its own tenant's plan would only refuse what the same
/// phone gets signed out.</para>
/// </remarks>
public sealed class ModuleGateEndpointFilter(TenantModules module) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            return await next(context);

        var services = http.RequestServices;
        if (services.GetRequiredService<ICurrentUser>().TenantId is not { } tenantId)
            return await next(context);

        var status = await services
            .GetRequiredService<ISubscriptionStatusService>()
            .GetStatusAsync(tenantId, http.RequestAborted);

        var enabled = status.EffectiveModules();
        return module.Split().Any(enabled.Contains)
            ? await next(context)
            : CustomResults.Problem(Result.Failure(ModuleAccess.NotEnabled(module)));
    }
}
