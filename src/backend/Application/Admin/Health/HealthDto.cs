namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Response model for the health check endpoint.
/// </summary>
public record HealthDto
{
    /// <summary>
    /// Overall health status.
    /// </summary>
    public required HealthStatus Status { get; init; }

    /// <summary>
    /// Timestamp when the health check was performed.
    /// </summary>
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>
    /// Harem provider status.
    /// </summary>
    public required ProviderStatusDto Harem { get; init; }

    /// <summary>
    /// Altinkaynak provider status.
    /// </summary>
    public required ProviderStatusDto Altinkaynak { get; init; }
}

/// <summary>
/// Exchange rate provider status information.
/// </summary>
public record ProviderStatusDto
{
    /// <summary>
    /// Gold (XAU_TRY) currency status.
    /// </summary>
    public required CurrencyStatusDto Gold { get; init; }

    /// <summary>
    /// US Dollar (USD_TRY) currency status.
    /// </summary>
    public required CurrencyStatusDto Usd { get; init; }
}

/// <summary>
/// Individual currency status information.
/// </summary>
public record CurrencyStatusDto
{
    /// <summary>
    /// Whether this currency has data in the database.
    /// </summary>
    public bool HasData { get; init; }

    /// <summary>
    /// Timestamp of the most recent data for this currency.
    /// </summary>
    public DateTimeOffset? LastDataReceived { get; init; }

    /// <summary>
    /// Whether this currency's data is stale (older than 5 minutes).
    /// </summary>
    public bool IsStale { get; init; }

    /// <summary>
    /// Latest buying price for this currency.
    /// </summary>
    public decimal? BuyingPrice { get; init; }

    /// <summary>
    /// Latest selling price for this currency.
    /// </summary>
    public decimal? SellingPrice { get; init; }
}
