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
            .MapGet(GetStatus, "status")
            .WithName("GetExchangeRateStatus")
            .WithSummary("Get current exchange rate status")
            .WithDescription(
                "Returns a unified exchange rate snapshot (Gold, Silver, USD, EUR) with provider validity, "
                    + "health status, and per-provider diagnostics. "
                    + "Accessible to any authenticated user."
            )
            .Produces<ExchangeRateStatusDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetMetalGramRate, "gram-rate")
            .WithName("GetMetalGramRate")
            .WithSummary("Get the rate money converts into grams of fine metal at")
            .WithDescription(
                "Returns the has-altın (or fine-silver) gram rate in the requested currency — the same "
                    + "figure the sale handler converts a metal-denominated residual at, so the counter "
                    + "previews the exact number that will be written. Null price means no usable rate."
            )
            .Produces<MetalGramRateDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);
    }

    private static async Task<IResult> GetStatus(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetExchangeRateStatusQuery(), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetMetalGramRate(
        [AsParameters] GetMetalGramRateQuery query,
        ISender sender,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
