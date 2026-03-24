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
    )
    {
        var profitMultiplier = 1 + profitMargin / 100m;

        decimal? baseTryPrice = product.PricingMode switch
        {
            PricingMode.GramBased
                when product.Workmanship.HasValue && product.Purity.HasValue && product.NetWeight.HasValue =>
                GetMetalRate(product.MetalType, ctx) is decimal metalRate
                    ? (product.Workmanship.Value + KaratFineness.GetFineness(product.Purity.Value))
                        * product.NetWeight.Value
                        * metalRate
                        * profitMultiplier
                    : null,

            PricingMode.FixedCost when product.FixedCostInfo is { } info => ctx.FiatTryRates.GetValueOrDefault(
                info.Currency
            )
                is decimal fixedRate
                    and > 0m
                ? info.Cost * fixedRate * profitMultiplier
                : null,

            _ => null,
        };

        return baseTryPrice is { } price ? ConvertToDisplayCurrency(price, ctx) : (0m, ctx.DisplayCurrency);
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
    /// Both fields are set together — if the rate price is unavailable, neither is populated.
    /// The rate is converted from TRY to the tenant's display currency so the value is
    /// consistent with <see cref="ProductBaseDto.CurrencyCode"/>.
    /// </summary>
    public static void EnrichMetalRateDisplay(ProductDto dto, PriceCalculationContext ctx)
    {
        if (dto.PricingMode != PricingMode.GramBased)
            return;

        var rateInfo = dto.MetalType == MetalType.Gold ? ctx.Gold : ctx.Silver;
        if (rateInfo is not { Price: { } tryPrice })
            return;

        // Metal rates are always sourced in TRY (XAU_TRY / XAG_TRY).
        // Convert to the tenant's display currency so the frontend can display
        // the rate with the correct symbol without any client-side conversion.
        // Guard: only assign when the conversion actually succeeded for the
        // requested currency — if the fiat rate is unavailable, ConvertToDisplayCurrency
        // falls back to TRY while CurrencyCode may already be USD/EUR, which would
        // recreate the original symbol-mismatch bug.
        var (convertedPrice, actualCurrency) = ConvertToDisplayCurrency(tryPrice, ctx);
        if (actualCurrency != ctx.DisplayCurrency)
            return;

        dto.MetalRateDisplay = convertedPrice;
        dto.MetalRateProvider = rateInfo.Source switch
        {
            Provider.Harem => "Harem",
            Provider.Altinkaynak => "AK",
            var s => s?.ToString(), // null-safe fallback for null or future Provider values
        };
    }

    /// <summary>Enriches <see cref="ProductDto"/> with S3 image URLs for detail views.</summary>
    /// <remarks>
    /// Images arrive pre-sorted by <c>DisplayOrder</c> (ascending) from Mapster projection.
    /// The first image in the sorted collection becomes the main image.
    /// </remarks>
    public static void EnrichDetailImages(ProductDto dto, IS3ImageService s3ImageService)
    {
        if (dto.Images is not { Count: > 0 })
            return;

        var mainImageSet = false;
        foreach (var img in dto.Images)
        {
            var urls = s3ImageService.GetImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.MediumUrl = urls.Medium;
            img.LargeUrl = urls.Large;

            if (!mainImageSet)
            {
                dto.MainImageUrl = urls.Large;
                mainImageSet = true;
            }
        }
    }

    /// <summary>
    /// Returns the spot rate (gram price) for the given metal type from the context.
    /// Returns null if the rate is unavailable.
    /// </summary>
    /// <param name="metalType">Gold or Silver</param>
    /// <param name="ctx">Price calculation context containing rates</param>
    /// <returns>Gram price for the metal, or null if unavailable</returns>
    private static decimal? GetMetalRate(MetalType metalType, PriceCalculationContext ctx) =>
        metalType == MetalType.Gold ? ctx.Gold?.Price : ctx.Silver?.Price;

    /// <summary>
    /// Converts a TRY price to the target display currency using the provided exchange rate context.
    /// If the target currency is TRY or the rate is missing/zero, returns the price as TRY.
    /// </summary>
    /// <param name="tryPrice">Price in Turkish Lira (TRY)</param>
    /// <param name="ctx">Price calculation context with currency and rates</param>
    /// <returns>Tuple of (converted price, display currency)</returns>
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
