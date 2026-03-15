using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.S3;

namespace KuyumSmart.Api.Extensions;

public static class HealthCheckExtensions
{
    /// <summary>
    /// Registers health check services.
    /// Tags "ready" are used for the /readyz liveness-and-readiness endpoint.
    /// </summary>
    public static IServiceCollection AddHealthCheckServices(this IServiceCollection services)
    {
        services
            .AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"])
            .AddCheck<S3HealthCheck>("s3", tags: ["ready"]);

        return services;
    }

    /// <summary>
    /// Maps health check endpoints:
    /// <list type="bullet">
    ///   <item><term>/healthz</term><description>All registered checks (liveness)</description></item>
    ///   <item><term>/readyz</term><description>Only "ready"-tagged checks (readiness)</description></item>
    /// </list>
    /// Both endpoints are anonymous — no authentication required for infrastructure probes.
    /// </summary>
    public static WebApplication MapHealthCheckEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/healthz").AllowAnonymous();

        app.MapHealthChecks("/readyz", new() { Predicate = r => r.Tags.Contains("ready") }).AllowAnonymous();

        return app;
    }
}
