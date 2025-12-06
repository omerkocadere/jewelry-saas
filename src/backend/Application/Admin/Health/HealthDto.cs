namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Response model for the health check endpoint.
/// </summary>
public record HealthDto
{
    /// <summary>
    /// Overall health status: "Healthy" or "Degraded".
    /// </summary>
    public required string Status { get; init; }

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
    /// Whether the provider has data in the database.
    /// </summary>
    public bool HasData { get; init; }

    /// <summary>
    /// Timestamp of the most recent data from this provider.
    /// </summary>
    public DateTimeOffset? LastDataReceived { get; init; }

    /// <summary>
    /// Whether the provider's data is stale (older than 5 minutes).
    /// </summary>
    public bool IsStale { get; init; }
}
