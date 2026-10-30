using System.Security.Claims;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Infrastructure.Authentication;

namespace KuyumSmart.Infrastructure.Tenancy;

/// <summary>Whose rows a principal's work touches: the one rule from who someone is to a data scope.</summary>
/// <remarks>
/// <para>A request takes its scope from it (<c>DataScopeMiddleware</c>), and so does the cookie's re-check, which runs
/// before the request has one (<c>SessionVersionStampValidator</c>): the two cannot answer one principal
/// differently.</para>
/// <list type="bullet">
///   <item><description>A tenant claim: that tenant. An impersonated session carries the target's claim, so it reads
///   the target's tenant.</description></item>
///   <item><description>A SuperAdmin with none: the platform.</description></item>
///   <item><description>Anyone else, the anonymous and an account with neither: no one's rows.</description></item>
/// </list>
/// </remarks>
public static class PrincipalScope
{
    public static DataScope Of(ClaimsPrincipal principal)
    {
        if (!principal.IsAuthenticated())
            return DataScope.None;

        if (principal.GetTenantId() is { } tenant)
            return DataScope.Tenant(tenant);

        return principal.IsSuperAdmin() ? DataScope.Platform : DataScope.None;
    }
}
