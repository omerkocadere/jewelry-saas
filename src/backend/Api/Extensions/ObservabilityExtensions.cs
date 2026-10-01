using KuyumSmart.Api.Middleware;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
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
    /// Registers Serilog request logging. The per-request level is chosen by
    /// <see cref="ResolveRequestLogLevel"/>: 5xx / exceptions → <see cref="LogEventLevel.Error"/>;
    /// 429 → <see cref="LogEventLevel.Warning"/>; health probes and SSE streams →
    /// <see cref="LogEventLevel.Debug"/>; everything else → <see cref="LogEventLevel.Information"/>.
    /// <para>A refused request's completion event carries <c>ClientIp</c> — see <see cref="EnrichRequestLog"/>.</para>
    /// <para>Must be placed <b>early</b> in the pipeline to capture the full request/response cycle.</para>
    /// </summary>
    public static WebApplication UseObservabilityRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = ResolveRequestLogLevel;
            options.EnrichDiagnosticContext = EnrichRequestLog;
        });
        return app;
    }

    /// <summary>
    /// Names the caller's address on a request the app refused (4xx): a failed login, a rejected device key, a scan
    /// walk's 404s, a 429 — anonymous abuse, whose address is the only identity it has, whether or not a limiter
    /// trips. A request that succeeded logs no address. Anonymous traffic is mostly a jeweler's own customers opening a
    /// product's QR page, and a signed-in caller is already named by <c>UserId</c>; neither needs a trail of addresses
    /// in an external log store. A 5xx is the app's failure, not the caller's.
    /// </summary>
    private static void EnrichRequestLog(IDiagnosticContext diagnosticContext, HttpContext httpContext)
    {
        if (httpContext.Response.StatusCode is >= 400 and < 500)
            diagnosticContext.Set("ClientIp", httpContext.GetClientIp());
    }

    /// <summary>
    /// Chooses the Serilog level for a completed request. Priority order is deliberate: failures
    /// always win, then rate-limit rejections, then expected noise (health probes, long-lived SSE
    /// streams) is demoted to <see cref="LogEventLevel.Debug"/> to keep the
    /// <see cref="LogEventLevel.Information"/> stream signal-rich; everything else stays Information.
    /// </summary>
    /// <param name="httpContext">The completed request; its status code, path and response content type decide the level.</param>
    /// <param name="elapsedMs">Request duration in ms, supplied by Serilog — not used here.</param>
    /// <param name="ex">The unhandled exception the request ended with, if any.</param>
    private static LogEventLevel ResolveRequestLogLevel(HttpContext httpContext, double elapsedMs, Exception? ex)
    {
        // Failures surface at Error regardless of route — a 5xx (including an unhealthy health probe)
        // is always worth seeing.
        if (ex is not null || httpContext.Response.StatusCode >= 500)
            return LogEventLevel.Error;

        // A 429 is a signal, not traffic: someone is hammering an endpoint (brute force, enumeration,
        // a runaway script) or a limit is sized below real use. Where OTLP export is configured the
        // Microsoft.AspNetCore.RateLimiting meter counts rejections per policy; without it this event
        // is the only record, and either way it is the one that names the caller — so it has to be
        // visible. It stays one event per request: an attack makes the log louder, not longer.
        if (httpContext.Response.StatusCode == StatusCodes.Status429TooManyRequests)
            return LogEventLevel.Warning;

        // Expected, high-volume / long-lived traffic — demoted to Debug so it doesn't drown out real
        // requests at Information:
        //  • health probes fire every few seconds.
        //  • SSE streams stay open for hours; Serilog logs their full lifetime as Elapsed on close,
        //    which at Information looks like a multi-hour "slow request" and poisons request-duration
        //    metrics. The SSE pump emits its own honest open/close log (also Debug) instead.
        if (IsHealthProbe(httpContext) || IsServerSentEventsResponse(httpContext))
            return LogEventLevel.Debug;

        return LogEventLevel.Information;
    }

    /// <summary>True for the liveness/readiness probe paths (<c>/healthz</c>, <c>/readyz</c>).</summary>
    private static bool IsHealthProbe(HttpContext httpContext) =>
        httpContext.Request.Path.StartsWithSegments("/healthz")
        || httpContext.Request.Path.StartsWithSegments("/readyz");

    /// <summary>
    /// True when the response is a Server-Sent Events stream (<c>text/event-stream</c>). Used to
    /// recognize long-lived SSE connections at request-completion time regardless of the route.
    /// Matched by content-type so every SSE endpoint (current and future) is covered without
    /// hardcoding paths.
    /// </summary>
    private static bool IsServerSentEventsResponse(HttpContext httpContext) =>
        httpContext.Response.ContentType?.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Registers <see cref="LogContextMiddleware"/> to enrich all downstream Serilog log entries
    /// with authenticated user identity: <c>UserId</c>, <c>TenantId</c>, and <c>UserName</c>.
    /// When impersonation is active, <c>ImpersonatorId</c> is added to the per-request completion
    /// event via <c>IDiagnosticContext</c> (visible in Serilog's request summary log).
    /// <para>Must be registered <b>after</b> <c>UseAuthentication()</c> so that claims are available, and
    /// <b>before</b> <c>UseRateLimiter()</c> so a rejected request still logs who sent it.</para>
    /// </summary>
    public static WebApplication UseIdentityEnrichment(this WebApplication app)
    {
        app.UseMiddleware<LogContextMiddleware>();
        return app;
    }

    /// <summary>
    /// Leaves the rate feed's successful poll out of every sink. Development logs each EF command at
    /// Information, and a poll a second was 43% of a development day's lines — enough to scroll anything
    /// that mattered out of the console. Only the success: a poll that fails or times out logs at Error and
    /// still gets through, which is how the nightly lock on <c>ExchangeRates</c> was found. Production logs
    /// commands at Warning, so there it changes nothing.
    /// </summary>
    public static LoggerConfiguration ExcludingRateFeedPoll(this LoggerConfiguration configuration) =>
        configuration.Filter.ByExcluding(IsRateFeedPollSuccess);

    /// <summary>Whether <paramref name="logEvent"/> is a logged command of the rate feed's poll, below Warning.</summary>
    internal static bool IsRateFeedPollSuccess(LogEvent logEvent) =>
        logEvent.Level < LogEventLevel.Warning
        && logEvent.Properties.TryGetValue("commandText", out var sql)
        && sql is ScalarValue { Value: string text }
        && RateFeedPoll.IsPoll(text);
}
