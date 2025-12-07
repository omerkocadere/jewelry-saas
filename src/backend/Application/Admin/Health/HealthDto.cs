namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Response model for the health check endpoint.
/// </summary>
public record HealthDto
{
    /// <summary>
    /// Overall system health status.
    /// </summary>
    public required HealthStatus Status { get; init; }

    /// <summary>
    /// Timestamp when the health check was performed.
    /// </summary>
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>
    /// Gold (XAU_TRY) validation result with both providers' data.
    /// </summary>
    public required CurrencyValidationResult Gold { get; init; }

    /// <summary>
    /// US Dollar (USD_TRY) validation result with both providers' data.
    /// Nullable because not all providers support USD (e.g., Altinkaynak only provides Gold).
    /// </summary>
    public CurrencyValidationResult? Usd { get; init; }
}
