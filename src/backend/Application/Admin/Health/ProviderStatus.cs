namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Represents the validation status of a single exchange rate provider.
/// Each provider is evaluated independently based on data freshness and anomaly detection.
/// </summary>
public enum ProviderStatus
{
    /// <summary>
    /// Provider data is fresh (within MaxStaleMinutes) and passes anomaly detection.
    /// Can be safely used for operations.
    /// </summary>
    Valid,

    /// <summary>
    /// Provider has data but it's too old (older than MaxStaleMinutes).
    /// Should not be used for operations but can be displayed for informational purposes.
    /// </summary>
    Stale,

    /// <summary>
    /// Provider data is fresh but shows anomalous behavior (deviates significantly from historical average).
    /// Cannot be trusted for operations without additional validation.
    /// </summary>
    Anomalous,

    /// <summary>
    /// No data available from this provider.
    /// Provider might be down or never fetched data.
    /// </summary>
    Missing,
}
