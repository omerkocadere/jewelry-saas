using Microsoft.EntityFrameworkCore;
using RateAgent.Data;
using RateAgent.Models;

namespace RateAgent.Endpoints;

/// <summary>
/// Minimal API endpoints for rate queries.
/// </summary>
public static class RateEndpoints
{
    public static void MapRateEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/rates").WithTags("Rates");

        group
            .MapGet("/latest", GetLatestRates)
            .WithName("GetLatestRates")
            .WithSummary("Get latest rate from each provider")
            .Produces<LatestRatesResponse>();

        group
            .MapGet("/provider/{provider}", GetRatesByProvider)
            .WithName("GetRatesByProvider")
            .WithSummary("Get recent rates from a specific provider")
            .Produces<RateResponse[]>();

        group
            .MapGet("/history", GetRateHistory)
            .WithName("GetRateHistory")
            .WithSummary("Get rate history for a date range")
            .Produces<RateResponse[]>();

        group
            .MapGet("/currency/{currency}", GetRatesByCurrency)
            .WithName("GetRatesByCurrency")
            .WithSummary("Get recent rates for a specific currency")
            .Produces<RateResponse[]>();
    }

    /// <summary>
    /// GET /rates/latest - Returns the most recent rate from each provider for each currency.
    /// </summary>
    private static async Task<IResult> GetLatestRates(RateAgentDbContext db, CancellationToken ct)
    {
        var latestRates = await db
            .ExchangeRates.GroupBy(r => new { r.Provider, r.CurrencyCode })
            .Select(g => g.OrderByDescending(r => r.QueryDate).First())
            .ToListAsync(ct);

        var response = new LatestRatesResponse
        {
            Timestamp = DateTimeOffset.UtcNow,
            Rates = latestRates.Select(MapToResponse).ToArray(),
        };

        return Results.Ok(response);
    }

    /// <summary>
    /// GET /rates/provider/{provider}?count=50 - Returns recent rates from specific provider.
    /// </summary>
    private static async Task<IResult> GetRatesByProvider(
        Provider provider,
        RateAgentDbContext db,
        int count = 50,
        CancellationToken ct = default
    )
    {
        if (count is < 1 or > 1000)
            return Results.BadRequest("Count must be between 1 and 1000");

        var rates = await db
            .ExchangeRates.Where(r => r.Provider == provider)
            .OrderByDescending(r => r.QueryDate)
            .Take(count)
            .ToListAsync(ct);

        return Results.Ok(rates.Select(MapToResponse).ToArray());
    }

    /// <summary>
    /// GET /rates/currency/{currency}?count=50 - Returns recent rates for specific currency.
    /// </summary>
    private static async Task<IResult> GetRatesByCurrency(
        CurrencyCode currency,
        RateAgentDbContext db,
        int count = 50,
        CancellationToken ct = default
    )
    {
        if (count is < 1 or > 1000)
            return Results.BadRequest("Count must be between 1 and 1000");

        var rates = await db
            .ExchangeRates.Where(r => r.CurrencyCode == currency)
            .OrderByDescending(r => r.QueryDate)
            .Take(count)
            .ToListAsync(ct);

        return Results.Ok(rates.Select(MapToResponse).ToArray());
    }

    /// <summary>
    /// GET /rates/history?from=2024-01-01&to=2024-01-02&provider=Harem&currency=XAU_TRY
    /// </summary>
    private static async Task<IResult> GetRateHistory(
        RateAgentDbContext db,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        Provider? provider = null,
        CurrencyCode? currency = null,
        int count = 1000,
        CancellationToken ct = default
    )
    {
        if (count is < 1 or > 10000)
            return Results.BadRequest("Count must be between 1 and 10000");

        var query = db.ExchangeRates.AsQueryable();

        if (from.HasValue)
            query = query.Where(r => r.QueryDate >= from.Value);

        if (to.HasValue)
            query = query.Where(r => r.QueryDate <= to.Value);

        if (provider.HasValue)
            query = query.Where(r => r.Provider == provider.Value);

        if (currency.HasValue)
            query = query.Where(r => r.CurrencyCode == currency.Value);

        var rates = await query.OrderByDescending(r => r.QueryDate).Take(count).ToListAsync(ct);

        return Results.Ok(rates.Select(MapToResponse).ToArray());
    }

    private static RateResponse MapToResponse(ExchangeRate rate) =>
        new()
        {
            Id = rate.Id,
            Provider = rate.Provider.ToString(),
            CurrencyCode = rate.CurrencyCode.ToString(),
            BuyingPrice = rate.BuyingPrice,
            SellingPrice = rate.SellingPrice,
            RateDate = rate.RateDate,
            QueryDate = rate.QueryDate,
        };
}

#region Response DTOs

public sealed class LatestRatesResponse
{
    public DateTimeOffset Timestamp { get; init; }
    public RateResponse[] Rates { get; init; } = [];
}

public sealed class RateResponse
{
    public int Id { get; init; }
    public required string Provider { get; init; }
    public required string CurrencyCode { get; init; }
    public decimal BuyingPrice { get; init; }
    public decimal SellingPrice { get; init; }
    public DateTimeOffset RateDate { get; init; }
    public DateTimeOffset QueryDate { get; init; }
}

#endregion
