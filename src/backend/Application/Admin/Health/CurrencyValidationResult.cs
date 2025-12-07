using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Exchange rate validation result and API response model.
/// Contains raw data from both providers, validation status, and cross-provider comparison.
/// Serves both as service result (Application layer) and API DTO (serializable to frontend).
/// </summary>
public record CurrencyValidationResult
{
    // ═══════════════════════════════════════════════════════════════════════════════
    // RAW DATA - Always available (even if validation fails)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Latest exchange rate from Harem provider (may be stale or null).
    /// </summary>
    public ExchangeRate? HaremRate { get; init; }

    /// <summary>
    /// Latest exchange rate from Altinkaynak provider (may be stale or null).
    /// </summary>
    public ExchangeRate? AltinkaynakRate { get; init; }

    // ═══════════════════════════════════════════════════════════════════════════════
    // PROVIDER STATUS - Individual evaluation
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Validation status of Harem provider (Valid/Stale/Anomalous/Missing).
    /// </summary>
    public ProviderStatus HaremStatus { get; init; }

    /// <summary>
    /// Validation status of Altinkaynak provider (Valid/Stale/Anomalous/Missing).
    /// </summary>
    public ProviderStatus AltinkaynakStatus { get; init; }

    // ═══════════════════════════════════════════════════════════════════════════════
    // VALIDATION RESULT
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Whether this data can be safely used for business operations.
    /// </summary>
    public bool IsValidForOperations { get; init; }

    /// <summary>
    /// Validated best price after cross-provider comparison.
    /// Null when IsValidForOperations is false.
    /// </summary>
    public decimal? BestPrice { get; init; }

    /// <summary>
    /// Which provider was selected as the source of BestPrice.
    /// Provider.None when IsValidForOperations is false.
    /// </summary>
    public Provider PreferredProvider { get; init; } = Provider.None;

    // ═══════════════════════════════════════════════════════════════════════════════
    // CROSS-PROVIDER COMPARISON
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Whether both providers agreed on price (within threshold).
    /// </summary>
    public bool ProvidersAgree { get; init; }

    /// <summary>
    /// Absolute price difference between providers (in TRY).
    /// Null if only one provider has data.
    /// </summary>
    public decimal? PriceDifference { get; init; }

    // ═══════════════════════════════════════════════════════════════════════════════
    // OPERATIONAL FLAGS & REJECTION
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Whether system is using Altinkaynak as fallback (Harem unavailable).
    /// </summary>
    public bool FallbackModeEnabled { get; init; }

    /// <summary>
    /// Human-readable Turkish explanation of why validation failed.
    /// Null when IsValidForOperations is true.
    /// </summary>
    public string? RejectionReason { get; init; }

    // ═══════════════════════════════════════════════════════════════════════════════
    // HELPER METHODS - For extracting provider-specific data
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Gets the rate for a specific provider.
    /// </summary>
    public ExchangeRate? GetRate(Provider provider) => provider == Provider.Harem ? HaremRate : AltinkaynakRate;

    /// <summary>
    /// Gets the status for a specific provider.
    /// </summary>
    public ProviderStatus GetStatus(Provider provider) => provider == Provider.Harem ? HaremStatus : AltinkaynakStatus;

    /// <summary>
    /// Whether this provider is the active one being used for operations.
    /// </summary>
    public bool IsActiveProvider(Provider provider) => IsValidForOperations && PreferredProvider == provider;
}
