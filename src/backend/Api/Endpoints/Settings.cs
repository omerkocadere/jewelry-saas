using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Tenants.UpdateCurrency;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Tenant-level settings managed by TenantAdmin users.
/// Route prefix: /api/settings
/// </summary>
public class Settings : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPut(UpdateCurrency, "currency")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    [EndpointName(nameof(UpdateCurrency))]
    [EndpointSummary("Update the tenant's preferred display currency")]
    [EndpointDescription(
        "Sets the currency in which product prices are displayed to this tenant's users. Prices are always calculated internally in TRY; this setting controls display conversion."
    )]
    private static async Task<IResult> UpdateCurrency(ISender sender, UpdateTenantCurrencyCommand request)
    {
        var result = await sender.Send(request);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
