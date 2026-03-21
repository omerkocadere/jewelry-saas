namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Configuration options for ExchangeRateService validation thresholds.
/// These values can be modified at runtime via appsettings.json.
/// Changes take effect immediately (no restart required) thanks to IOptionsSnapshot.
/// </summary>
public class ExchangeRateOptions
{
    /// <summary>
    /// Configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "ExchangeRate";

    /// <summary>
    /// Maximum allowed price difference between Harem and AltinKaynak sources (in TRY).
    /// Default: 20 TL
    /// </summary>
    public int MaxPriceDifferenceThreshold { get; set; } = 20;

    /// <summary>
    /// Maximum allowed deviation from historical average (percentage).
    /// If a single source deviates more than this from recent average, it's considered anomalous.
    /// Default: 5%
    /// </summary>
    public int MaxDeviationPercentage { get; set; } = 5;

    /// <summary>
    /// Maximum age of rate data in minutes before it's considered stale.
    /// Default: 15 minutes
    /// </summary>
    public int MaxStaleMinutes { get; set; } = 15;

    /// <summary>
    /// Time window for calculating historical average (in hours).
    /// Default: 1 hour
    /// </summary>
    public int HistoricalAverageHours { get; set; } = 1;

    /// <summary>
    /// Whether to use AltinKaynak as fallback when Harem is unavailable.
    /// If false, system will return error when Harem is down (stricter validation).
    /// If true, system will use AltinKaynak when Harem is unavailable (more resilient).
    /// Default: true (allow fallback)
    /// </summary>
    public bool UseFallbackProvider { get; set; } = true;
}
