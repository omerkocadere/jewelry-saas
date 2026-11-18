using KuyumSmart.Infrastructure.Tenancy;

namespace KuyumSmart.Api.Middleware;

/// <summary>
/// Sets the request's data scope from the principal authentication produced (<see cref="PrincipalScope"/>).
/// </summary>
/// <remarks>
/// Straight after <c>UseAuthentication()</c>, so every middleware and endpoint after it reads in the scope it sets. The
/// cookie's own re-check runs inside authentication, before this, and looks its user up in a scope of its own
/// (<c>SessionVersionStampValidator</c>), from the same rule.
/// </remarks>
public sealed class DataScopeMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, DataScopeHolder scope)
    {
        scope.SetOnce(PrincipalScope.Of(context.User));
        return next(context);
    }
}
