using KuyumSmart.Api.Middleware;
using Serilog;
using Serilog.Events;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Pipeline extensions for observability concerns: request logging and per-request
/// identity enrichment of the Serilog log context.
/// </summary>
public static class ObservabilityExtensions
{
    /// <summary>
    /// Registers Serilog request logging with appropriate log levels per endpoint type.
    /// Health-check probes are suppressed to <see cref="LogEventLevel.Debug"/> to reduce noise.
    /// 5xx responses and unhandled exceptions are elevated to <see cref="LogEventLevel.Error"/>.
    /// <para>Must be placed <b>early</b> in the pipeline to capture the full request/response cycle.</para>
    /// </summary>
    public static WebApplication UseObservabilityRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = static (httpContext, _, ex) =>
            {
                if (
                    httpContext.Request.Path.StartsWithSegments("/healthz")
                    || httpContext.Request.Path.StartsWithSegments("/readyz")
                )
                    return LogEventLevel.Debug;

                if (ex is not null || httpContext.Response.StatusCode >= 500)
                    return LogEventLevel.Error;

                return LogEventLevel.Information;
            };
        });

        return app;
    }

    /// <summary>
    /// Registers <see cref="LogContextMiddleware"/> to enrich all downstream Serilog log entries
    /// with authenticated user identity: <c>UserId</c>, <c>TenantId</c>, and <c>UserName</c>.
    /// When impersonation is active, <c>ImpersonatorId</c> is added to the per-request completion
    /// event via <c>IDiagnosticContext</c> (visible in Serilog's request summary log).
    /// <para>Must be registered <b>after</b> <c>UseAuthentication()</c> so that claims are available.</para>
    /// </summary>
    public static WebApplication UseIdentityEnrichment(this WebApplication app)
    {
        app.UseMiddleware<LogContextMiddleware>();
        return app;
    }
}
