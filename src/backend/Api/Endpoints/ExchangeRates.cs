using KuyumSmart.Application.ExchangeRates.GetCashRate;
using KuyumSmart.Application.ExchangeRates.GetMetalGramRate;
using KuyumSmart.Application.ExchangeRates.GetStatus;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Exchange rate status endpoint — accessible to any authenticated user.
/// All store roles (StoreStaff, TenantAdmin, SuperAdmin) need live market rates.
/// Returns the unified ExchangeRateStatusDto consumed by both the product-list bar and the
/// SuperAdmin dashboard.
/// </summary>
public class ExchangeRates : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetExchangeRateStatus, "status")
            .Produces<ExchangeRateStatusDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetMetalGramRate, "gram-rate")
            .Produces<MetalGramRateDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        groupBuilder
            .MapGet(GetCashRate, "cash-rate")
            .Produces<CashRateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);
    }

    /// <summary>Get current exchange rate status</summary>
    /// <remarks>
    /// Returns a unified exchange rate snapshot (Gold, Silver, USD, EUR) with provider validity, health status, and
    /// per-provider diagnostics. Accessible to any authenticated user.
    /// </remarks>
    internal static async Task<IResult> GetExchangeRateStatus(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetExchangeRateStatusQuery(), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the rate money converts into grams of fine metal at</summary>
    /// <remarks>
    /// Returns the has-altın (or fine-silver) gram rate in the requested currency — the same figure the sale handler
    /// converts a metal-denominated residual at, so the counter previews the exact number that will be written. Null
    /// price means no usable rate.
    /// </remarks>
    internal static async Task<IResult> GetMetalGramRate(
        [AsParameters] GetMetalGramRateQuery query,
        ISender sender,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get a foreign note's market kur against lira</summary>
    /// <remarks>
    /// The bid and ask the counter trades a dollar or euro note from, before the tenant's own spread — for the
    /// valuation settings page to preview what a spread charges. Null prices mean no usable rate.
    /// </remarks>
    internal static async Task<IResult> GetCashRate(
        [AsParameters] GetCashRateQuery query,
        ISender sender,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
