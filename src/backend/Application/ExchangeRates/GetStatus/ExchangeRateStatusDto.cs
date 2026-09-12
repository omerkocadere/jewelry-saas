using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>Gold-centric overall health: Healthy (primary), Degraded (fallback), Unhealthy (unavailable).</summary>
public enum HealthStatus
{
    Healthy,
    Degraded,
    Unhealthy,
}

/// <summary>
/// Unified exchange rate snapshot for the status bar and the platform dashboard.
/// All rates are denominated in the tenant's display currency.
/// </summary>
public record ExchangeRateStatusDto
{
    public required HealthStatus Status { get; init; }
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>Gold gram rate. <see cref="RateItem.Pair"/> = "HAS/{displayCurrency}" — has altın, the gram of fine gold scrap is valued against.</summary>
    public required RateItem Gold { get; init; }

    /// <summary>Silver gram rate. <see cref="RateItem.Pair"/> = "XAG/{displayCurrency}".</summary>
    public required RateItem Silver { get; init; }

    /// <summary>First fiat cross-rate. Full pair label is in <see cref="RateItem.Pair"/>.</summary>
    public required RateItem Fiat1 { get; init; }

    /// <summary>Second fiat cross-rate. Full pair label is in <see cref="RateItem.Pair"/>.</summary>
    public required RateItem Fiat2 { get; init; }

    /// <summary>
    /// Every instrument, one per <see cref="CurrencyCode"/> member, ordered by enum value.
    /// Populated for SuperAdmin callers only. Prices are unmodified feed values.
    /// </summary>
    public IReadOnlyList<RateItem> AllRates { get; init; } = [];
}

/// <summary>
/// Resolved price and validity for a single instrument.
/// The compact fields drive the product-list bar; <see cref="Providers"/> is SuperAdmin-only.
/// </summary>
public record RateItem
{
    /// <summary>Full pair label built by the backend (e.g. "HAS/TRY", "USD/TRY", "EUR/USD").</summary>
    public string Pair { get; init; } = string.Empty;

    /// <summary>The price to trade on. Null when no feed is usable.</summary>
    public decimal? Price { get; init; }

    /// <summary>True when the primary feed is down and a substitute is carrying the price.</summary>
    public bool IsFallback { get; init; }

    /// <summary>Name of the feed serving <see cref="Price"/>, null when unavailable.</summary>
    public string? Provider { get; init; }

    /// <summary>Localized explanation of why there is no price. Null when there is one.</summary>
    public string? RejectionReason { get; init; }

    /// <summary>
    /// What each feed is saying, in priority order.
    /// </summary>
    /// <remarks>
    /// <para><b>A list, because how many feeds exist is a deployment fact.</b> This used to be two
    /// fixed fields named after two vendors, which asserted that both existed on every deployment.
    /// One of them may write nothing at all, and a screen built on the fixed shape drew a permanently
    /// empty column for it — training everyone to ignore the column that would matter if a feed were
    /// ever added.</para>
    ///
    /// <para>The primary feed is always present, reported <see cref="ProviderStatus.Missing"/> when it
    /// has gone quiet, because that is an incident. Any other feed appears only when it has data.</para>
    ///
    /// <para>Empty for non-SuperAdmin callers — a shop sees its price, not the plumbing behind it.</para>
    /// </remarks>
    public IReadOnlyList<ProviderReadingDto> Providers { get; init; } = [];

    /// <summary>No feed had a usable reading.</summary>
    public static readonly RateItem Unavailable = new();
}

/// <summary>What one feed is quoting on one instrument, and whether it can be trusted.</summary>
/// <param name="Provider">The feed.</param>
/// <param name="Status">Whether its newest reading may be priced against.</param>
/// <param name="Rate">The reading itself, or null when the feed has gone quiet.</param>
/// <param name="DeviationPercent">
/// How far the reading sits from what this same feed was quoting just before, or null when there was
/// nothing to compare against. Shown even when the reading passes: a figure creeping toward the
/// threshold is the only warning a feed gives before it breaks.
/// </param>
public sealed record ProviderReadingDto(
    Provider Provider,
    ProviderStatus Status,
    ProviderQuote? Rate,
    decimal? DeviationPercent
);

/// <summary>One feed's reading, as the diagnostics screen needs it.</summary>
/// <param name="BuyingPrice">The feed's bid.</param>
/// <param name="SellingPrice">The feed's ask.</param>
/// <param name="QueryDate">When the row was written — how old the number on screen is.</param>
/// <param name="SourceSymbol">
/// The feed's own name for the instrument this was read from. The mapping from a feed symbol to an
/// instrument is the one part of the pipeline no price could reveal: a rate arriving from the wrong
/// symbol looks exactly like one arriving from the right symbol.
/// </param>
/// <remarks>
/// <b>Deliberately not the <see cref="ExchangeRate"/> entity.</b> Serving the entity put its primary
/// key and its storage columns on the public API, which made every migration a breaking contract
/// change. These four fields are what the screen reads; the names match the entity's so the change
/// costs consumers a type, not a rewrite.
/// </remarks>
public sealed record ProviderQuote(
    decimal BuyingPrice,
    decimal SellingPrice,
    DateTimeOffset QueryDate,
    string? SourceSymbol
)
{
    /// <summary>Projects a stored reading, or null when the feed had none.</summary>
    public static ProviderQuote? From(ExchangeRate? rate) =>
        rate is null ? null : new ProviderQuote(rate.BuyingPrice, rate.SellingPrice, rate.QueryDate, rate.SourceSymbol);
}
