using System.Security.Claims;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Tenancy;

namespace KuyumSmart.Api.Middleware;

/// <summary>Sets the request's data scope from the principal authentication produced.</summary>
/// <remarks>
/// <list type="bullet">
///   <item><description>A principal with a tenant claim: that tenant. An impersonated session carries the target's
///   claim, so it reads the target's tenant.</description></item>
///   <item><description>A SuperAdmin with none: the platform.</description></item>
///   <item><description>Anyone else, the anonymous included: no one's rows.</description></item>
/// </list>
/// <para>Straight after <c>UseAuthentication()</c>, so every middleware and endpoint after it reads in the scope it
/// sets. The cookie's own re-check runs inside authentication, before this, and looks its user up in a scope of its
/// own (<c>SessionVersionStampValidator</c>).</para>
/// </remarks>
public sealed class DataScopeMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, DataScopeHolder scope)
    {
        scope.Set(ScopeOf(context.User));
        return next(context);
    }

    private static DataScope ScopeOf(ClaimsPrincipal user)
    {
        if (!user.IsAuthenticated())
            return DataScope.None;

        if (user.GetTenantId() is { } tenant)
            return DataScope.Tenant(tenant);

        return user.IsSuperAdmin() ? DataScope.Platform : DataScope.None;
    }
}
