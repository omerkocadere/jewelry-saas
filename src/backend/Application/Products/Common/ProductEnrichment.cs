using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Static helpers for product price calculation and DTO enrichment, shared across query handlers.</summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates the display price based on pricing mode.
    /// Metal rates and conversion factors in <paramref name="ctx"/> are already denominated in the
    /// tenant's display currency — no intermediate TRY conversion is needed.
    /// Returns (0, ctx.DisplayCurrency) when required rates are unavailable.
    /// </summary>
    /// <param name="profitMargin">Passed separately: nullable in <see cref="ProductDto"/> (nulled for non-owners), non-nullable in <see cref="ProductSummaryDto"/>.</param>
    public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
        ProductBaseDto product,
        decimal profitMargin,
        PriceCalculationContext ctx
    )
    {
        var profitMultiplier = 1 + profitMargin / 100m;

        decimal? displayPrice = product.PricingMode switch
        {
            PricingMode.GramBased
                when product.Workmanship.HasValue && product.Purity.HasValue && product.NetWeight.HasValue =>
                GetMetalRate(product.MetalType, ctx) is decimal metalRate
                    ? (product.Workmanship.Value + product.Purity.Value.GetFineness())
                        * product.NetWeight.Value
                        * metalRate
                        * profitMultiplier
                    : null,

            PricingMode.FixedCost when product.FixedCostInfo is { } info => ctx.ConversionRates.GetValueOrDefault(
                info.Currency
            )
                is decimal conversionRate
                    and > 0m
                ? info.Cost * conversionRate * profitMultiplier
                : null,

            _ => null,
        };

        return displayPrice is { } price ? (Math.Round(price, 2), ctx.DisplayCurrency) : (0m, ctx.DisplayCurrency);
    }

    /// <summary>
    /// Localizes <see cref="ProductBaseDto.CategoryName"/> using <see cref="ProductBaseDto.CategoryCode"/>.
    /// </summary>
    public static void EnrichCategoryName(ProductBaseDto dto, ILocalizer localizer)
    {
        dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];
    }

    /// <summary>
    /// Sets <see cref="ProductDto.MetalRateDisplay"/> and <see cref="ProductDto.MetalRateProvider"/>
    /// from context rates. No-op for FixedCost products (fields remain null).
    /// The metal rate in the context is already in the tenant's display currency —
    /// no conversion needed.
    /// </summary>
    public static void EnrichMetalRateDisplay(ProductDto dto, PriceCalculationContext ctx)
    {
        if (dto.PricingMode != PricingMode.GramBased)
            return;

        // Validator enforces MetalType is required for GramBased on writes.
        // Degrade gracefully for any stale data rather than failing the read.
        if (!dto.MetalType.HasValue)
            return;

        var rateInfo = dto.MetalType == MetalType.Gold ? ctx.Gold : ctx.Silver;
        if (rateInfo is null)
            return;

        dto.MetalRateDisplay = Math.Round(rateInfo.Price, 3);

        // The feed's name, not a display label. Abbreviating it here ("AK") put a vendor's initials in
        // an API field and left the client no way to render it in its own language.
        dto.MetalRateProvider = rateInfo.Source.ToString();
    }

    /// <summary>Enriches <see cref="ProductDto"/> with CloudFront signed image URLs for detail views.</summary>
    /// <remarks>
    /// Small and Large are always populated. Medium is left null (detail/edit views use Small + Large only).
    /// Images arrive pre-sorted by <c>DisplayOrder</c> (ascending) from Mapster projection.
    /// URLs are signed with a daily-snap expiry.
    /// </remarks>
    public static void EnrichDetailImages(ProductDto dto, ICloudFrontSigningService cfSigningService) =>
        SignDetailImages(dto.Images, cfSigningService);

    /// <summary>
    /// Signs Small + Large CloudFront URLs on a bare image list — the shared step behind
    /// <see cref="EnrichDetailImages"/> and write handlers that return a product's gallery directly
    /// (e.g. AI Studio's link/replace) without re-querying the whole product just to sign its images.
    /// </summary>
    public static void SignDetailImages(IEnumerable<ProductImageDto> images, ICloudFrontSigningService cfSigningService)
    {
        foreach (var img in images)
        {
            var urls = cfSigningService.GetSignedImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.LargeUrl = urls.Large;
        }
    }

    /// <summary>
    /// Returns the metal gram rate in the display currency from the context.
    /// Returns null if the rate is unavailable.
    /// </summary>
    private static decimal? GetMetalRate(MetalType? metalType, PriceCalculationContext ctx) =>
        metalType switch
        {
            MetalType.Gold => ctx.Gold?.Price,
            MetalType.Silver => ctx.Silver?.Price,
            _ => null,
        };
}
