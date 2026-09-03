using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.GetSettings;
using KuyumSmart.Application.Tenants.UpdateAllowPublicProducts;
using KuyumSmart.Application.Tenants.UpdateCurrency;
using KuyumSmart.Application.Tenants.UpdateLabelDefaults;
using KuyumSmart.Application.Tenants.UpdateSellerLatitude;
using KuyumSmart.Application.Tenants.UpdateVaultTransferApproval;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Tenant-level settings managed by TenantAdmin users.
/// Route prefix: /api/settings
/// </summary>
public class Settings : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetSettings, "")
            .WithSummary("Get all tenant settings")
            .Produces<TenantSettingsDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapPut(UpdateCurrency, "currency")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateAllowPublicProducts, "public-products")
            .WithSummary("Toggle tenant-wide public product access via QR/shortcode URLs")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateLabelDefaults, "label-defaults")
            .WithSummary("Update tenant default label type and sheet size")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateVaultTransferApproval, "vault-transfer-approval")
            .WithSummary("Set how much approval moving value between the shop's own drawers needs")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateSellerLatitude, "seller-latitude")
            .WithSummary("Set how far outside the shop's own price staff may close a deal")
            .WithDescription(
                "A percentage, both directions: selling, the floor is the label less this; buying, the "
                    + "ceiling is the shop's standard plus it. Zero means the shop's figure is the limit. "
                    + "Owners are not bound by it. Requires TenantAdmin."
            )
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    [EndpointSummary("Set the seller's negotiating latitude")]
    private static async Task<IResult> UpdateSellerLatitude(ISender sender, UpdateSellerLatitudeCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> GetSettings(ISender sender)
    {
        var result = await sender.Send(new GetTenantSettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Update the tenant's preferred display currency")]
    [EndpointDescription(
        "Sets the currency in which product prices are displayed to this tenant's users. Prices are calculated directly in the chosen currency using direct exchange rates."
    )]
    private static async Task<IResult> UpdateCurrency(ISender sender, UpdateTenantCurrencyCommand request)
    {
        var result = await sender.Send(request);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> UpdateAllowPublicProducts(
        ISender sender,
        UpdateAllowPublicProductsCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> UpdateLabelDefaults(ISender sender, UpdateTenantLabelDefaultsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> UpdateVaultTransferApproval(
        ISender sender,
        UpdateVaultTransferApprovalCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
