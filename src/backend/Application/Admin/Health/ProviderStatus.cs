namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Represents the validation status of a single exchange rate provider.
/// Each provider is evaluated independently based on snapshot presence and anomaly detection.
/// Providers absent from the request-scoped snapshot (no data within AnomalyWindowMinutes) are Missing.
/// </summary>
public enum ProviderStatus
{
    /// <summary>
    /// Provider data is in the snapshot and passes anomaly detection.
    /// Can be safely used for operations.
    /// </summary>
    Valid,

    /// <summary>
    /// Provider data is in the snapshot but shows anomalous behavior:
    /// either BuyingPrice/SellingPrice is zero/negative, or the price deviates from the
    /// recent average by more than <c>MaxDeviationPercentage</c>.
    /// Cannot be trusted for operations.
    /// </summary>
    Anomalous,

    /// <summary>
    /// No data available from this provider within the current snapshot window.
    /// Provider may be down, delayed, or never configured.
    /// </summary>
    Missing,
}
