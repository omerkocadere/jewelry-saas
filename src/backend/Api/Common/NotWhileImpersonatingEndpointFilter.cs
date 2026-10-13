using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Api.Common;

/// <summary>Refuses an endpoint group to an impersonated session: what it serves is the shop's owner's to read in their own
/// session, never a SuperAdmin's wearing the owner's account.</summary>
/// <remarks>
/// <para>For compliance material — a review, or an identification record with its signed form and ID photos. The group's
/// policy already admits TenantAdmins only; an impersonated session is an owner's account in someone else's hands. A
/// review can lead to a suspicious-transaction report, whose existence may be told to nobody (5549 md. 4/2, Tedbirler
/// md. 29); an identification record holds a customer's identity and its photos, which the platform keeps only on the
/// shop's behalf and for safekeeping, not to look through.</para>
/// <para>On the group, not in each handler: an endpoint added to the group is closed without anyone remembering to
/// close it.</para>
/// </remarks>
public sealed class NotWhileImpersonatingEndpointFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().ImpersonatorId is null
            ? next(context)
            : ValueTask.FromResult<object?>(
                CustomResults.Problem(Result.Failure(ComplianceErrors.NotWhileImpersonating))
            );
}
