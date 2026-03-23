using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Static helpers for product price calculation and DTO enrichment, shared across query handlers.</summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates the product's display price based on its pricing mode.
    /// Returns (0, ctx.DisplayCurrency) when required rates are unavailable.
    /// </summary>
    public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
        PricingMode mode,
        MetalType metalType,
        decimal? workmanship,
        Karat? purity,
        decimal? netWeight,
        decimal profitMargin,
        FixedCostInfo? fixedCostInfo,
        PriceCalculationContext ctx
    ) =>
        mode switch
        {
            PricingMode.FixedCost when fixedCostInfo is not null => CalculateFixedDisplayPrice(
                fixedCostInfo.Cost,
                profitMargin,
                ctx.DisplayCurrency,
                ctx.FiatTryRates.GetValueOrDefault(fixedCostInfo.Currency),
                ctx.DisplayCurrencyRate
            ),
            PricingMode.MetalRate when workmanship.HasValue && purity.HasValue && netWeight.HasValue =>
                CalculateDisplayPrice(
                    workmanship.Value,
                    purity.Value,
                    netWeight.Value,
                    metalType == MetalType.Gold ? ctx.GoldRate : ctx.SilverRate,
                    profitMargin,
                    ctx.DisplayCurrency,
                    ctx.DisplayCurrencyRate
                ),
            _ => (0m, ctx.DisplayCurrency),
        };

    /// <summary>Sets <see cref="ProductDto.MetalRateDisplay"/> from the context rates. Null for FixedCost products.</summary>
    public static void EnrichMetalRateDisplay(ProductDto dto, PriceCalculationContext ctx) =>
        dto.MetalRateDisplay =
            dto.PricingMode == PricingMode.MetalRate
#pragma warning disable S3358 // nested ternary required for inline expression clarity
                ? (dto.MetalType == MetalType.Gold ? ctx.GoldRate : ctx.SilverRate)
#pragma warning restore S3358
                : null;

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

    private static (decimal Price, DisplayCurrency Currency) CalculateDisplayPrice(
        decimal workmanship,
        Karat purity,
        decimal netWeight,
        decimal? metalRate,
        decimal profitMargin,
        DisplayCurrency currency,
        decimal? displayCurrencyRate
    )
    {
        if (!metalRate.HasValue)
            return (0m, currency);

        var cost = workmanship + KaratFineness.GetFineness(purity);
        var tryPrice = cost * netWeight * metalRate.Value * (1 + profitMargin / 100m);
        return ConvertToDisplayCurrency(tryPrice, currency, displayCurrencyRate);
    }

    private static (decimal Price, DisplayCurrency Currency) CalculateFixedDisplayPrice(
        decimal fixedCost,
        decimal profitMargin,
        DisplayCurrency displayCurrency,
        decimal? fixedCurrencyTryRate,
        decimal? displayCurrencyRate
    )
    {
        // fixedCurrencyTryRate is 1.0 when fixedCostCurrency == TRY
        if (fixedCurrencyTryRate is null or 0)
            return (0m, displayCurrency);

        var sellingPrice = fixedCost * (1 + profitMargin / 100m);
        var tryPrice = sellingPrice * fixedCurrencyTryRate.Value;
        return ConvertToDisplayCurrency(tryPrice, displayCurrency, displayCurrencyRate);
    }

    private static (decimal Price, DisplayCurrency Currency) ConvertToDisplayCurrency(
        decimal tryPrice,
        DisplayCurrency currency,
        decimal? displayCurrencyRate
    )
    {
        if (currency == DisplayCurrency.TRY || displayCurrencyRate is null or 0)
            return (Math.Round(tryPrice, 2), DisplayCurrency.TRY);

        return (Math.Round(tryPrice / displayCurrencyRate.Value, 2), currency);
    }
}
