using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Static helper for product price calculation and enrichment shared across query handlers.
/// </summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Converts a TRY amount to the tenant's display currency.
    /// Falls back to TRY when currency is TRY or the exchange rate is unavailable.
    /// </summary>
    public static (decimal Price, DisplayCurrency Currency) ConvertToDisplayCurrency(
        decimal tryPrice,
        DisplayCurrency currency,
        decimal? currencyRate
    )
    {
        if (currency == DisplayCurrency.TRY || currencyRate is null or 0)
            return (tryPrice, DisplayCurrency.TRY);

        return (Math.Round(tryPrice / currencyRate.Value, 2), currency);
    }

    /// <summary>
    /// Calculates the product price in the tenant's display currency.
    /// Returns (0, TRY) when the gold rate is unavailable.
    /// </summary>
    public static (decimal Price, DisplayCurrency Currency) CalculateDisplayPrice(
        decimal workmanshipRate,
        Karat purity,
        decimal netWeight,
        decimal? goldRate,
        decimal profitMargin,
        DisplayCurrency currency,
        decimal? currencyRate
    )
    {
        if (!goldRate.HasValue)
            return (0m, DisplayCurrency.TRY);

        var cost = workmanshipRate + KaratFineness.GetFineness(purity);
        var tryPrice = Math.Round(cost * netWeight * goldRate.Value * (1 + profitMargin / 100m), 2);
        return ConvertToDisplayCurrency(tryPrice, currency, currencyRate);
    }

    /// <summary>
    /// Enriches ProductDto with S3 image URLs for detail views.
    /// </summary>
    public static void EnrichDetailImages(ProductDto dto, IS3ImageService s3ImageService)
    {
        if (dto.Images is not { Count: > 0 })
            return;

        if (dto.Images.Find(i => i.DisplayOrder == 1)?.ImageKey is { } mainKey)
            dto.MainImageUrl = s3ImageService.GetImageUrls(mainKey).Large;

        foreach (var img in dto.Images)
        {
            var urls = s3ImageService.GetImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.MediumUrl = urls.Medium;
            img.LargeUrl = urls.Large;
        }
    }
}
