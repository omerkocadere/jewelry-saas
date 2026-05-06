using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Configuration;

/// <summary>
/// OpenTelemetry configuration options (service identity + sampling).
/// Bound from the <c>"OpenTelemetry"</c> section in appsettings.
/// OTLP endpoint and auth headers come from the standard env vars
/// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> / <c>OTEL_EXPORTER_OTLP_HEADERS</c>
/// and are NOT part of this class.
/// </summary>
public sealed class OpenTelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    /// <summary>Logical service name emitted in every span / metric / log record.</summary>
    public string ServiceName { get; init; } = "kuyumsmart-api";

    /// <summary>
    /// Head-sampling ratio for non-development environments (0.0–1.0).
    /// Uses <c>ParentBasedSampler(TraceIdRatioBasedSampler)</c> — the decision is made
    /// at the root span based on the trace ID, not after the full trace is collected.
    /// Development always samples 100 %. Default: 0.1 (10 %).
    /// </summary>
    [Range(0.0, 1.0, ErrorMessage = "SamplingRatio must be between 0.0 and 1.0.")]
    public double SamplingRatio { get; init; } = 0.1;
}
