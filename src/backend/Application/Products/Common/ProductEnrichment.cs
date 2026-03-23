using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Static helpers for product price calculation and DTO enrichment, shared across query handlers.</summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates the display price based on pricing mode.
    /// Returns (0, ctx.DisplayCurrency) when required rates are unavailable.
    /// </summary>
    /// <param name="profitMargin">Passed separately: nullable in <see cref="ProductDto"/> (nulled for non-owners), non-nullable in <see cref="ProductSummaryDto"/>.</param>
    public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
        ProductBaseDto product,
        decimal profitMargin,
        PriceCalculationContext ctx
    ) =>
        product.PricingMode switch
        {
            PricingMode.MetalRate
                when product.Workmanship.HasValue && product.Purity.HasValue && product.NetWeight.HasValue =>
                (product.MetalType == MetalType.Gold ? ctx.Gold?.Price : ctx.Silver?.Price) is decimal metalRate
                    ? ConvertToDisplayCurrency(
                        (product.Workmanship.Value + KaratFineness.GetFineness(product.Purity.Value))
                            * product.NetWeight.Value * metalRate * (1 + profitMargin / 100m),
                        ctx
                    )
                    : (0m, ctx.DisplayCurrency),

            PricingMode.FixedCost when product.FixedCostInfo is { } info =>
                ctx.FiatTryRates.GetValueOrDefault(info.Currency) is decimal fixedRate and > 0m
                    ? ConvertToDisplayCurrency(
                        info.Cost * fixedRate * (1 + profitMargin / 100m),
                        ctx
                    )
                    : (0m, ctx.DisplayCurrency),

            _ => (0m, ctx.DisplayCurrency),
        };

    /// <summary>
    /// Sets <see cref="ProductDto.MetalRateDisplay"/> and <see cref="ProductDto.MetalRateProvider"/>
    /// from context rates. No-op for FixedCost products (fields remain null).
    /// </summary>
    public static void EnrichMetalRateDisplay(ProductDto dto, PriceCalculationContext ctx)
    {
        if (dto.PricingMode != PricingMode.MetalRate)
            return;

        var rateInfo = dto.MetalType == MetalType.Gold ? ctx.Gold : ctx.Silver;
        dto.MetalRateDisplay = rateInfo?.Price;
        dto.MetalRateProvider = rateInfo?.Source switch
        {
            Provider.Harem => "Harem",
            Provider.Altinkaynak => "AK",
            null => null,
            var s => s.ToString(), // safe fallback for future Provider values
        };
    }

    /// <summary>Enriches <see cref="ProductDto"/> with S3 image URLs for detail views.</summary>
    public static void EnrichDetailImages(ProductDto dto, IS3ImageService s3ImageService)
    {
        if (dto.Images is not { Count: > 0 })
            return;

        foreach (var img in dto.Images)
        {
            var urls = s3ImageService.GetImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.MediumUrl = urls.Medium;
            img.LargeUrl = urls.Large;

            if (img.DisplayOrder == 1)
                dto.MainImageUrl = urls.Large;
        }
    }

    private static (decimal Price, DisplayCurrency Currency) ConvertToDisplayCurrency(
        decimal tryPrice,
        PriceCalculationContext ctx
    )
    {
        var rate = ctx.FiatTryRates.GetValueOrDefault(ctx.DisplayCurrency);
        if (ctx.DisplayCurrency == DisplayCurrency.TRY || rate is null or 0)
            return (Math.Round(tryPrice, 2), DisplayCurrency.TRY);

        return (Math.Round(tryPrice / rate.Value, 2), ctx.DisplayCurrency);
    }
}
