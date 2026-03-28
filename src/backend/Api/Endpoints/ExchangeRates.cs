using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.ExchangeRates.GetStatus;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Exchange rate status endpoint — accessible to any authenticated user.
/// All store roles (TenantStaff, TenantAdmin, SuperAdmin) need live market rates.
/// Returns the unified ExchangeRateStatusDto consumed by both the product-list bar and the
/// SuperAdmin dashboard.
/// </summary>
public class ExchangeRates : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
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
    }

    private static async Task<IResult> GetStatus(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetExchangeRateStatusQuery(), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
