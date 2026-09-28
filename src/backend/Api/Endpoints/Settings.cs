using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.GetSettings;
using KuyumSmart.Application.Tenants.UpdateAllowPublicProducts;
using KuyumSmart.Application.Tenants.UpdateCurrency;
using KuyumSmart.Application.Tenants.Logo;
using KuyumSmart.Application.Tenants.UpdateLabelDefaults;
using KuyumSmart.Application.Tenants.UpdatePriceScreenCurrencies;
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
            .Produces<TenantSettingsDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapPut(UpdateCurrency, "currency")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateAllowPublicProducts, "public-products")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateLabelDefaults, "label-defaults")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateVaultTransferApproval, "vault-transfer-approval")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateSellerLatitude, "seller-latitude")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UploadTenantLogo, "logo")
            .Produces<string>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy)
            // IFormFile endpoints get antiforgery metadata by default; CSRF is SameSite=Lax + CORS here
            // (docs/auth/COOKIE-AUTH-MIGRATION.md).
            .DisableAntiforgery();

        groupBuilder
            .MapDelete(RemoveTenantLogo, "logo")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdatePriceScreenCurrencies, "price-screen-currencies")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    /// <summary>Upload or replace the shop's logo</summary>
    /// <remarks>
    /// PNG, JPEG or WebP; kept as WebP at most 512 px on its longest side, transparency preserved. Returns
    /// its URL. Shown in the header of the shop's price screens. Requires TenantAdmin.
    /// </remarks>
    internal static async Task<IResult> UploadTenantLogo(IFormFile file, ISender sender, CancellationToken ct)
    {
        using var content = file.OpenReadStream();
        var result = await sender.Send(new UploadTenantLogoCommand(content), ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove the shop's logo</summary>
    /// <remarks>Price screens show the shop's name in its place. Requires TenantAdmin.</remarks>
    internal static async Task<IResult> RemoveTenantLogo(ISender sender)
    {
        var result = await sender.Send(new RemoveTenantLogoCommand());
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Turn the dollar and euro rows on the shop's price screens on or off</summary>
    /// <remarks>
    /// Turning them on requires acceptLegalNotice: a screen quoting exchange rates can be taken as evidence
    /// of unlicensed currency trade. Who accepted and when is recorded. Requires TenantAdmin.
    /// </remarks>
    internal static async Task<IResult> UpdatePriceScreenCurrencies(ISender sender, UpdatePriceScreenCurrenciesCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set how far outside the shop's own price staff may close a deal</summary>
    /// <remarks>
    /// A percentage, both directions: selling, the floor is the label less this; buying, the ceiling is the shop's
    /// standard plus it. Zero means the shop's figure is the limit. Owners are not bound by it. Requires TenantAdmin.
    /// </remarks>
    internal static async Task<IResult> UpdateSellerLatitude(ISender sender, UpdateSellerLatitudeCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Get all tenant settings</summary>
    internal static async Task<IResult> GetSettings(ISender sender)
    {
        var result = await sender.Send(new GetTenantSettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Update the tenant's preferred display currency</summary>
    /// <remarks>
    /// Sets the currency in which product prices are displayed to this tenant's users. Prices are calculated directly
    /// in the chosen currency using direct exchange rates.
    /// </remarks>
    internal static async Task<IResult> UpdateCurrency(ISender sender, UpdateTenantCurrencyCommand request)
    {
        var result = await sender.Send(request);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Toggle tenant-wide public product access via QR/shortcode URLs</summary>
    internal static async Task<IResult> UpdateAllowPublicProducts(
        ISender sender,
        UpdateAllowPublicProductsCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Update tenant default label type and sheet size</summary>
    internal static async Task<IResult> UpdateLabelDefaults(ISender sender, UpdateTenantLabelDefaultsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set how much approval moving value between the shop's own drawers needs</summary>
    internal static async Task<IResult> UpdateVaultTransferApproval(
        ISender sender,
        UpdateVaultTransferApprovalCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
