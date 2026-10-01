using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.Label;
using KuyumSmart.Infrastructure.Services.S3;

namespace KuyumSmart.Api.Extensions;

public static class HealthCheckExtensions
{
    /// <summary>The tag a check carries when <c>/readyz</c> waits on it.</summary>
    public const string ReadyTag = "ready";

    /// <summary>
    /// Registers health check services.
    /// Tags "ready" are used for the /readyz liveness-and-readiness endpoint.
    /// </summary>
    public static IServiceCollection AddHealthCheckServices(this IServiceCollection services)
    {
        services
            .AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>("database", tags: [ReadyTag])
            .AddCheck<S3HealthCheck>("s3", tags: [ReadyTag])
            // Untagged on purpose: a label-PDF fault shows on /healthz but must not pull the API out of /readyz.
            .AddCheck<LabelPdfHealthCheck>("label-pdf");

        return services;
    }

    /// <summary>
    /// Maps health check endpoints:
    /// <list type="bullet">
    ///   <item><term>/healthz</term><description>All registered checks (liveness)</description></item>
    ///   <item><term>/readyz</term><description>Only "ready"-tagged checks (readiness)</description></item>
    /// </list>
    /// Both are anonymous and answer one word: a probe reads the status code, and an anonymous endpoint gives
    /// away nothing more. Each check, one by one, is the SuperAdmin dashboard's (<c>/api/SystemHealth</c>).
    /// Every request runs its checks afresh; nothing runs them in the background.
    /// </summary>
    public static WebApplication MapHealthCheckEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/healthz").AllowAnonymous();

        app.MapHealthChecks("/readyz", new() { Predicate = r => r.Tags.Contains(ReadyTag) }).AllowAnonymous();

        return app;
    }
}
