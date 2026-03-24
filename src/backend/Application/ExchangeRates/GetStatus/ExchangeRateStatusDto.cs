using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>
/// Unified exchange rate snapshot returned by GET /api/exchange-rates/status.
/// Serves both the compact product-list status bar and the detailed SuperAdmin dashboard.
///
/// Product-list bar uses: GoldTry/SilverTry/UsdTry/EurTry
///   → RateItem.Price, IsValid, IsFallback, Provider, RejectionReason
///
/// Dashboard uses the same four items plus per-provider diagnostic objects on each RateItem:
///   → RateItem.Harem, RateItem.Altinkaynak (Rate, Status, DeviationPercent)
///   → Status (gold-centric overall health)
/// </summary>
public record ExchangeRateStatusDto
{
    /// <summary>
    /// Gold-centric overall health:
    ///   Healthy   = XAU/TRY valid with primary provider (Harem)
    ///   Degraded  = XAU/TRY valid but using fallback (Altinkaynak)
    ///   Unhealthy = XAU/TRY not valid for operations
    /// </summary>
    public required HealthStatus Status { get; init; }

    /// <summary>Timestamp when the snapshot was evaluated.</summary>
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>XAU/TRY — gold gram price in Turkish Lira.</summary>
    public required RateItem GoldTry { get; init; }

    /// <summary>XAG/TRY — silver gram price in Turkish Lira.</summary>
    public required RateItem SilverTry { get; init; }

    /// <summary>USD/TRY — Turkish Lira selling rate per 1 USD.</summary>
    public required RateItem UsdTry { get; init; }

    /// <summary>EUR/TRY — Turkish Lira selling rate per 1 EUR.</summary>
    public required RateItem EurTry { get; init; }
}

/// <summary>
/// Resolved price and validity flags for a single currency pair.
/// The compact fields (IsValid, IsFallback, Provider, RejectionReason) drive the product-list bar.
/// The provider detail objects (Harem, Altinkaynak) are populated only for SuperAdmin callers.
/// </summary>
public record RateItem
{
    // ─── Compact fields (product-list bar) ────────────────────────────────────

    /// <summary>
    /// Validated price ready for operations. TRY/g for metals, TRY/unit for fiat.
    /// Null when no provider is available or all are rejected.
    /// </summary>
    public decimal? Price { get; init; }

    /// <summary>True when the rate is resolved and safe to use for operations.</summary>
    public bool IsValid { get; init; }

    /// <summary>True when IsValid and the fallback provider (Altinkaynak) is serving the rate instead of primary (Harem).</summary>
    public bool IsFallback { get; init; }

    /// <summary>
    /// Name of the active provider ("Harem" or "Altinkaynak").
    /// Null when IsValid is false (no usable provider).
    /// </summary>
    public string? Provider { get; init; }

    /// <summary>Turkish explanation of why no valid rate is available. Null when IsValid is true.</summary>
    public string? RejectionReason { get; init; }

    // ─── Detail fields (dashboard, SuperAdmin only) ───────────────────────────

    /// <summary>Harem provider diagnostics. Rate and DeviationPercent are null for non-SuperAdmin callers.</summary>
    public ProviderInfo Harem { get; init; } = new();

    /// <summary>Altinkaynak provider diagnostics. Rate and DeviationPercent are null for non-SuperAdmin callers.</summary>
    public ProviderInfo Altinkaynak { get; init; } = new();
}

/// <summary>
/// Diagnostic data for a single exchange rate provider within a <see cref="RateItem"/>.
/// </summary>
public record ProviderInfo
{
    /// <summary>Raw rate record from this provider. Null when the provider has no data or caller is not SuperAdmin.</summary>
    public ExchangeRate? Rate { get; init; }

    /// <summary>
    /// Validation outcome: <see cref="ProviderStatus.Missing"/> when absent from the snapshot,
    /// <see cref="ProviderStatus.Anomalous"/> on bad/divergent data, <see cref="ProviderStatus.Valid"/> when usable.
    /// </summary>
    public ProviderStatus Status { get; init; } = ProviderStatus.Missing;

    /// <summary>
    /// Deviation of this provider's rate from its recent anomaly baseline (percentage).
    /// Non-null when the provider has data and a baseline is computable. Null for non-SuperAdmin callers.
    /// </summary>
    public decimal? DeviationPercent { get; init; }
}
