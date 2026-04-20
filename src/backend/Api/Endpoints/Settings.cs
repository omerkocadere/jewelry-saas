using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.GetLabelDefaults;
using KuyumSmart.Application.Tenants.UpdateCurrency;
using KuyumSmart.Application.Tenants.UpdateLabelDefaults;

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

        groupBuilder
            .MapGet(GetLabelDefaults, "label-defaults")
            .WithSummary("Get tenant default label type and sheet size")
            .Produces<TenantLabelDefaultsDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateLabelDefaults, "label-defaults")
            .WithSummary("Update tenant default label type and sheet size")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    [EndpointName(nameof(UpdateCurrency))]
    [EndpointSummary("Update the tenant's preferred display currency")]
    [EndpointDescription(
        "Sets the currency in which product prices are displayed to this tenant's users. Prices are calculated directly in the chosen currency using direct exchange rates."
    )]
    private static async Task<IResult> UpdateCurrency(ISender sender, UpdateTenantCurrencyCommand request)
    {
        var result = await sender.Send(request);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> GetLabelDefaults(ISender sender)
    {
        var result = await sender.Send(new GetTenantLabelDefaultsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> UpdateLabelDefaults(ISender sender, UpdateTenantLabelDefaultsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
