using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>Gold-centric overall health: Healthy (primary), Degraded (fallback), Unhealthy (unavailable).</summary>
public enum HealthStatus
{
    Healthy,
    Degraded,
    Unhealthy,
}

/// <summary>Per-provider validation outcome.</summary>
public enum ProviderStatus
{
    Valid,
    Anomalous,
    Missing,
}

/// <summary>Unified exchange rate snapshot for the status bar and SuperAdmin dashboard.</summary>
public record ExchangeRateStatusDto
{
    public required HealthStatus Status { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public required RateItem GoldTry { get; init; }
    public required RateItem SilverTry { get; init; }
    public required RateItem UsdTry { get; init; }
    public required RateItem EurTry { get; init; }
}

/// <summary>
/// Resolved price and validity for a single currency pair.
/// Compact fields drive the product-list bar; Harem/Altinkaynak details are SuperAdmin-only.
/// </summary>
public record RateItem
{
    /// <summary>Validated operational price. Null when no provider is usable.</summary>
    public decimal? Price { get; init; }

    /// <summary>True when the fallback provider (Altinkaynak) is serving the rate.</summary>
    public bool IsFallback { get; init; }

    /// <summary>Active provider name ("Harem" / "Altinkaynak"), null when unavailable.</summary>
    public string? Provider { get; init; }

    /// <summary>Rejection explanation (Turkish). Null when valid.</summary>
    public string? RejectionReason { get; init; }

    public ProviderInfo Harem { get; init; } = ProviderInfo.Empty;
    public ProviderInfo Altinkaynak { get; init; } = ProviderInfo.Empty;

    public static readonly RateItem Unavailable = new();
}

/// <summary>Diagnostic data for a single exchange rate provider.</summary>
public sealed record ProviderInfo(
    ExchangeRate? Rate = null,
    ProviderStatus Status = ProviderStatus.Missing,
    decimal? DeviationPercent = null
)
{
    public static readonly ProviderInfo Empty = new();
}
