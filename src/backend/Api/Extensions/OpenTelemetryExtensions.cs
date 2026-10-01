using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Sinks.OpenTelemetry;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// OpenTelemetry — vendor-neutral observability. Exports traces, metrics, and logs
/// to any OTLP-compatible backend (Grafana Cloud, Aspire Dashboard, self-host LGTM).
/// </summary>
/// <remarks>
/// Endpoint and credentials come from standard OTel env vars
/// (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, <c>OTEL_EXPORTER_OTLP_HEADERS</c>) so the same code
/// works in dev (Aspire Dashboard at <c>http://localhost:4318</c>) and prod (Grafana Cloud
/// OTLP gateway). Exporter is auto-disabled when no endpoint is configured.
/// </remarks>
public static class OpenTelemetryExtensions
{
    // Standard OpenTelemetry environment variable names (spec-defined, not custom).
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string OtlpHeadersKey = "OTEL_EXPORTER_OTLP_HEADERS";

    // OTel resource semantic convention attribute keys (opentelemetry-specification/tree/main/specification/resource/semantic_conventions).
    // No separate NuGet package exists for these — defining them as constants avoids magic strings and makes them refactor-safe.
    private const string AttributeServiceName = "service.name";
    private const string AttributeServiceVersion = "service.version";
    private const string AttributeServiceInstanceId = "service.instance.id";
    private const string AttributeDeploymentEnvironment = "deployment.environment";

    // Evaluated once at startup — avoids repeated reflection calls.
    private static readonly string ServiceVersion =
        typeof(OpenTelemetryExtensions).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    /// <summary>
    /// Registers OpenTelemetry tracing and metrics. Logs are bridged through Serilog
    /// (see <see cref="ConfigureSerilogOpenTelemetrySink"/>).
    /// </summary>
    public static IServiceCollection AddOpenTelemetryObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        string serviceInstanceId
    )
    {
        var otelOptions =
            configuration.GetSection(OpenTelemetryOptions.SectionName).Get<OpenTelemetryOptions>() ?? new();
        var serviceName = otelOptions.ServiceName;

        // IConfiguration already includes environment variables (AddEnvironmentVariables is added
        // automatically by WebApplication.CreateBuilder). No need for a secondary
        // Environment.GetEnvironmentVariable fallback.
        var otlpEndpoint = configuration[OtlpEndpointKey];

        // No endpoint configured → skip the OTel pipeline entirely.
        // Avoids exporter retry storms when running without an OTLP collector (e.g. unit tests).
        if (string.IsNullOrWhiteSpace(otlpEndpoint))
            return services;

        var sampleRatio = Math.Clamp(environment.IsDevelopment() ? 1.0 : otelOptions.SamplingRatio, 0.0, 1.0);

        services
            .AddOpenTelemetry()
            .ConfigureResource(r =>
                r.AddService(serviceName, serviceVersion: ServiceVersion, serviceInstanceId: serviceInstanceId)
                    .AddAttributes([
                        new KeyValuePair<string, object>(AttributeDeploymentEnvironment, environment.EnvironmentName),
                    ])
            )
            .WithTracing(tracing =>
            {
                tracing
                    .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(sampleRatio)))
                    .AddSource($"{KuyumSmartTelemetry.SourceNamePrefix}.*")
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        // Health-check probes are noisy and chew through the trace quota.
                        options.Filter = ctx =>
                        {
                            var path = ctx.Request.Path.Value;
                            if (string.IsNullOrEmpty(path))
                                return true;
                            return !(
                                path.StartsWith("/healthz", StringComparison.OrdinalIgnoreCase)
                                || path.StartsWith("/readyz", StringComparison.OrdinalIgnoreCase)
                                || path.StartsWith("/metrics", StringComparison.OrdinalIgnoreCase)
                            );
                        };
                    })
                    .AddHttpClientInstrumentation()
                    .AddSqlClientInstrumentation(options =>
                    {
                        options.RecordException = true;
                        // Hangfire's own storage traffic (200 ms queue poll, locks, expiration sweeps) is ~99%
                        // of all SQL the app runs — it buries the app's queries and burns the trace quota.
                        // Recognised by the Application Name Hangfire connects under.
                        //
                        // The rate feed's once-a-second poll is the same kind of traffic — half of all
                        // production spans before it was left out. Recognised by the query tag it carries,
                        // a marker put there for this, not by matching the SQL itself. The filter runs
                        // before the command does, so a failed poll leaves no span either; it still logs
                        // at Error, and the logs are where a stalled feed shows.
                        options.Filter = command => !HangfireSqlConnection.Owns(command) && !RateFeedPoll.Owns(command);
                    })
                    // No EF Core instrumentation: it re-emits every SqlClient command as a parent span carrying
                    // the same SQL, and is still beta. Database tracing belongs at the ADO.NET layer — the
                    // setup Microsoft ships in Aspire.Microsoft.EntityFrameworkCore.SqlServer (dotnet/aspire#2814).
                    // EF Core's own metrics are separate and stay on below (AddMeter).
                    // AWS SDK instrumentation: traces S3 PutObject/GetObject calls only.
                    // Note: CloudFront URL signing (AWSSDK.Extensions.CloudFront.Signers) is
                    // purely local RSA computation — it makes no network calls and produces no spans.
                    .AddAWSInstrumentation()
                    .AddOtlpExporter(o => o.Protocol = OtlpExportProtocol.HttpProtobuf);
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter($"{KuyumSmartTelemetry.SourceNamePrefix}.*")
                    // EF Core's built-in metrics meter (EF Core 9.0+). Surfaces DB health signals:
                    // queries, savechanges, active_dbcontexts, compiled-query cache hit/miss, and
                    // execution_strategy_operation_failures (how often connection-resiliency retries fire).
                    .AddMeter("Microsoft.EntityFrameworkCore")
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddProcessInstrumentation()
                    .AddOtlpExporter(o => o.Protocol = OtlpExportProtocol.HttpProtobuf);
            });

        // Registered here (after the OTLP endpoint guard above) so the service
        // only runs when OTel is actually enabled, preventing unnecessary DB polling
        // when running without an OTLP backend (e.g. unit tests, CI).
        // services.AddHostedService<BusinessMetricsService>();

        return services;
    }

    /// <summary>
    /// Adds the OpenTelemetry sink to the existing Serilog pipeline so log events flow to the
    /// same OTLP backend (preserving Serilog enrichers and request logging context).
    /// Call from the <see cref="HostBuilder"/> when configuring Serilog.
    /// </summary>
    public static LoggerConfiguration ConfigureSerilogOpenTelemetrySink(
        this LoggerConfiguration loggerConfiguration,
        IConfiguration configuration,
        IHostEnvironment environment,
        string serviceInstanceId
    )
    {
        var endpoint = configuration[OtlpEndpointKey];

        if (string.IsNullOrWhiteSpace(endpoint))
            return loggerConfiguration;

        var otelOptions =
            configuration.GetSection(OpenTelemetryOptions.SectionName).Get<OpenTelemetryOptions>() ?? new();
        var headersRaw = configuration[OtlpHeadersKey];

        var headers = ParseOtlpHeaders(headersRaw);

        // Guard against double-appending: some OTLP proxies already include the /v1/logs path.
        var baseUrl = endpoint.TrimEnd('/');
        var logsEndpoint = baseUrl.EndsWith("/v1/logs", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : baseUrl + "/v1/logs";

        loggerConfiguration.WriteTo.OpenTelemetry(o =>
        {
            o.Endpoint = logsEndpoint;
            o.Protocol = OtlpProtocol.HttpProtobuf;
            o.Headers = headers;
            o.ResourceAttributes = new Dictionary<string, object>
            {
                [AttributeServiceName] = otelOptions.ServiceName,
                [AttributeServiceVersion] = ServiceVersion,
                [AttributeServiceInstanceId] = serviceInstanceId,
                [AttributeDeploymentEnvironment] = environment.EnvironmentName,
            };
        });

        return loggerConfiguration;
    }

    private static Dictionary<string, string> ParseOtlpHeaders(string? raw)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
            return headers;

        foreach (var entry in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = entry.IndexOf('=');
            if (idx <= 0)
                continue;
            var key = entry[..idx].Trim();
            var value = entry[(idx + 1)..].Trim();
            if (key.Length > 0)
                headers[key] = value;
        }

        return headers;
    }
}
