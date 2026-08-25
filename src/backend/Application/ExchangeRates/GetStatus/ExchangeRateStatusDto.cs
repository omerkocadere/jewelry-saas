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

/// <summary>
/// Unified exchange rate snapshot for the status bar and SuperAdmin dashboard.
/// All rates are denominated in the tenant's display currency.
/// </summary>
public record ExchangeRateStatusDto
{
    public required HealthStatus Status { get; init; }
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>Gold gram rate. <see cref="RateItem.Pair"/> = "HAS/{displayCurrency}" (e.g. "HAS/TRY") — has altın, the gram of fine gold scrap is valued against.</summary>
    public required RateItem Gold { get; init; }

    /// <summary>Silver gram rate. <see cref="RateItem.Pair"/> = "XAG/{displayCurrency}" (e.g. "XAG/TRY").</summary>
    public required RateItem Silver { get; init; }

    /// <summary>First fiat cross-rate. Full pair label is in <see cref="RateItem.Pair"/>.</summary>
    public required RateItem Fiat1 { get; init; }

    /// <summary>Second fiat cross-rate. Full pair label is in <see cref="RateItem.Pair"/>.</summary>
    public required RateItem Fiat2 { get; init; }

    /// <summary>
    /// All raw provider rates, one per <see cref="CurrencyCode"/> enum member, ordered by enum value.
    /// Only populated for SuperAdmin callers. <see cref="RateItem.Pair"/> = "BASE/QUOTE"
    /// derived from the enum name (e.g. "HAS/TRY", "EUR/USD"). Prices are unmodified provider values.
    /// </summary>
    public IReadOnlyList<RateItem> AllRates { get; init; } = [];
}

/// <summary>
/// Resolved price and validity for a single currency pair.
/// Compact fields drive the product-list bar; Harem/Altinkaynak details are SuperAdmin-only.
/// </summary>
public record RateItem
{
    /// <summary>Full pair label built by the backend (e.g. "HAS/TRY", "USD/TRY", "EUR/USD").</summary>
    public string Pair { get; init; } = string.Empty;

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
