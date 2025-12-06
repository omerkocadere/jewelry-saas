using RateAgent.Data;
using RateAgent.Services.Altinkaynak;
using RateAgent.Services.Harem;

namespace RateAgent.Endpoints;

/// <summary>
/// Health check endpoint for monitoring service status.
/// </summary>
public static class HealthEndpoints
{
    public static void MapHealthEndpoints(this WebApplication app)
    {
        app.MapGet("/health", GetHealth)
            .WithName("GetHealth")
            .WithTags("Health")
            .WithSummary("Get service health status")
            .Produces<HealthResponse>();
    }

    private static async Task<IResult> GetHealth(
        RateAgentDbContext db,
        HaremFetcher haremFetcher,
        AltinkaynakFetcher altinkaynakFetcher,
        CancellationToken ct
    )
    {
        var now = DateTimeOffset.UtcNow;
        var staleThreshold = TimeSpan.FromMinutes(5);

        // Check database connectivity
        bool dbHealthy;
        try
        {
            await db.Database.CanConnectAsync(ct);
            dbHealthy = true;
        }
        catch
        {
            dbHealthy = false;
        }

        // Check Harem status
        var haremStatus = new ProviderStatus
        {
            Name = "Harem",
            IsConnected = haremFetcher.IsConnected,
            LastDataReceived = haremFetcher.LastDataReceived,
            IsStale =
                haremFetcher.LastDataReceived.HasValue
                && (now - haremFetcher.LastDataReceived.Value) > staleThreshold,
        };

        // Check Altinkaynak status
        var altinkaynakStatus = new ProviderStatus
        {
            Name = "Altinkaynak",
            IsConnected = true, // Polling-based, always "connected"
            LastDataReceived = altinkaynakFetcher.LastDataReceived,
            IsStale =
                altinkaynakFetcher.LastDataReceived.HasValue
                && (now - altinkaynakFetcher.LastDataReceived.Value) > staleThreshold,
        };

        var overallHealthy =
            dbHealthy
            && haremStatus.IsConnected
            && !haremStatus.IsStale
            && !altinkaynakStatus.IsStale;

        var response = new HealthResponse
        {
            Status = overallHealthy ? "Healthy" : "Degraded",
            Timestamp = now,
            Database = new DatabaseStatus { IsHealthy = dbHealthy },
            Providers = [haremStatus, altinkaynakStatus],
        };

        return overallHealthy ? Results.Ok(response) : Results.Json(response, statusCode: 503);
    }
}

#region Response DTOs

public sealed class HealthResponse
{
    public required string Status { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    public required DatabaseStatus Database { get; init; }
    public ProviderStatus[] Providers { get; init; } = [];
}

public sealed class DatabaseStatus
{
    public bool IsHealthy { get; init; }
}

public sealed class ProviderStatus
{
    public required string Name { get; init; }
    public bool IsConnected { get; init; }
    public DateTimeOffset? LastDataReceived { get; init; }
    public bool IsStale { get; init; }
}

#endregion
