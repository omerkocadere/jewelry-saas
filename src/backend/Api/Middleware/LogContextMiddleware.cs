using System.Security.Claims;
using KuyumSmart.Infrastructure.Authentication;
using Serilog.Context;
using IDiagnosticContext = Serilog.IDiagnosticContext;

namespace KuyumSmart.Api.Middleware;

/// <summary>
/// Pushes <c>UserId</c>, <c>TenantId</c>, <c>UserName</c>, and <c>ImpersonatorId</c>
/// into both Serilog's <see cref="LogContext"/> (for all downstream log entries) and
/// <see cref="IDiagnosticContext"/> (for the Serilog request completion event).
/// <para>Must run <b>after</b> authentication middleware so that claims are available.</para>
/// </summary>
public sealed class LogContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IDiagnosticContext diagnosticContext)
    {
        var user = context.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var tenantId = user.FindFirstValue(ClaimsPrincipalExtensions.TenantIdClaimType);
        var userName = user.Identity.Name;
        var impersonatorId = user.FindFirstValue(ClaimsPrincipalExtensions.ImpersonatorIdClaimType);

        // Enrich IDiagnosticContext so the Serilog request completion event includes identity context.
        diagnosticContext.Set("UserId", userId);
        diagnosticContext.Set("TenantId", tenantId);
        diagnosticContext.Set("UserName", userName);

        if (impersonatorId is not null)
        {
            diagnosticContext.Set("ImpersonatorId", impersonatorId);
        }

        // Push scoped properties into LogContext for all downstream log entries.
        using (LogContext.PushProperty("UserId", userId))
        using (LogContext.PushProperty("TenantId", tenantId))
        using (LogContext.PushProperty("UserName", userName))
        {
            await next(context);
        }
    }
}
