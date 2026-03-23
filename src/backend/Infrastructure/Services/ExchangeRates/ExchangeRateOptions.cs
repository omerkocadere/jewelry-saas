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
    /// Time window (in minutes) that drives the single batch DB query and anomaly detection.
    /// Only the most recent <c>SnapshotRowsPerPair</c> rows within this window are loaded into
    /// the request-scoped snapshot. A provider with no data here is reported as Missing.
    /// Capped at 43200 (30 days) to prevent <see cref="DateTimeOffset"/> overflow from values
    /// approaching <see cref="int.MaxValue"/>. Changes to this value require an app restart.
    /// Default: 5 minutes
    /// </summary>
    [Range(1, 43200, ErrorMessage = "AnomalyWindowMinutes must be between 1 and 43200 (30 days).")]
    public int AnomalyWindowMinutes { get; set; } = 5;

    /// <summary>
    /// Whether to use Altinkaynak as fallback when Harem is unavailable.
    /// If false, system returns an error when Harem is down (stricter validation).
    /// If true, system falls back to Altinkaynak when Harem is unavailable (more resilient).
    /// Default: true
    /// </summary>
    public bool UseFallbackProvider { get; set; } = true;
}
