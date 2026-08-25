using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Configuration options for ExchangeRateService validation thresholds.
/// All values are hot-reloaded from appsettings.json at runtime (no restart required) via IOptionsSnapshot.
/// </summary>
public class ExchangeRateOptions
{
    /// <summary>
    /// Configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "ExchangeRate";

    /// <summary>
    /// Maximum allowed deviation from the anomaly baseline (percentage).
    /// A rate deviating more than this from the recent window average is flagged as Anomalous.
    /// Default: 5%
    /// </summary>
    [Range(1, 100, ErrorMessage = "MaxDeviationPercentage must be between 1 and 100.")]
    public int MaxDeviationPercentage { get; set; } = 5;

    /// <summary>
    /// Freshness window (in minutes). A provider whose latest row is older than this is reported
    /// as <c>Missing</c>. Capped at 43200 (30 days) to prevent <see cref="DateTimeOffset"/>
    /// overflow from values approaching <see cref="int.MaxValue"/>.
    /// Default: 15 minutes
    /// </summary>
    /// <remarks>
    /// <b>This is how stale a price may be and still be charged.</b> Providers drop out — an unanswered
    /// call, a zeroed row — and a window covers the short ones without anyone noticing. Fifteen minutes
    /// is a deliberate trade: gold rarely moves enough in that time to matter, and shortening it makes
    /// the counter fall back to typed prices during outages a shop sees several times a day.
    /// </remarks>
    [Range(1, 43200, ErrorMessage = "AnomalyWindowMinutes must be between 1 and 43200 (30 days).")]
    public int AnomalyWindowMinutes { get; set; } = 15;

    /// <summary>
    /// Number of most-recent rows per (Provider, CurrencyCode) pair loaded into the request-scoped
    /// snapshot. These rows supply the latest rate and the anomaly-detection baseline (N-1 older rows).
    /// Higher values improve baseline stability at the cost of more DB rows per request.
    /// Minimum 2: at least one row for the latest rate and one for the baseline.
    /// Default: 10
    /// </summary>
    [Range(2, 100, ErrorMessage = "SnapshotRowsPerPair must be between 2 and 100.")]
    public int SnapshotRowsPerPair { get; set; } = 10;

    /// <summary>
    /// How long the in-process (L1) HybridCache entry for the rate snapshot lives.
    /// All HTTP requests that arrive within this window share one DB query.
    /// Altinkaynak polls every ~3 s; a 5-second TTL means at most one missed update
    /// per cache window — acceptable for a monitoring dashboard.
    /// Default: 5 seconds
    /// </summary>
    [Range(1, 300, ErrorMessage = "SnapshotCacheTtlSeconds must be between 1 and 300.")]
    public int SnapshotCacheTtlSeconds { get; set; } = 5;

    /// <summary>
    /// Write a captured price feed into <c>ExchangeRates</c> on a tick, standing in for the real
    /// provider until it exists. <b>Development only</b> — <see cref="DevExchangeRateFeedService"/>
    /// checks the environment as well, and both must agree before a single row is written.
    /// Default: false.
    /// </summary>
    /// <remarks>
    /// Off by default on purpose: the failure mode is a shop reading captured prices as live ones,
    /// which nothing in the number itself gives away.
    /// </remarks>
    public bool UseDevFeed { get; set; }

    /// <summary>
    /// Path to a capture to use instead of the embedded sample. Lets a fresh payload be dropped in
    /// without a rebuild. Ignored unless <see cref="UseDevFeed"/> is on.
    /// </summary>
    public string? DevFeedPath { get; set; }

    /// <summary>
    /// Whether to use Altinkaynak as fallback when Harem is unavailable.
    /// If false, system returns an error when Harem is down (stricter validation).
    /// If true, system falls back to Altinkaynak when Harem is unavailable (more resilient).
    /// Default: true
    /// </summary>
    public bool UseFallbackProvider { get; set; } = true;
}
