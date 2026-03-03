namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Static helper for product price calculation shared across query handlers.
/// </summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates product price from cost parameters and current gold rate.
    /// </summary>
    /// <remarks>
    /// Formula: Price = Cost * WeightInGrams * GoldRate * (1 + ProfitMargin / 100)
    /// </remarks>
    /// <returns>Calculated price, or 0 if exchange rate is unavailable.</returns>
    public static decimal CalculatePrice(
        decimal cost,
        decimal weightInGrams,
        decimal? exchangeRate,
        decimal profitMargin
    )
    {
        if (!exchangeRate.HasValue)
            return 0m;

        // All intermediate calculations remain in full decimal precision;
        // rounding to 2 decimal places is intentional for the final currency representation.
        var price = cost * weightInGrams * exchangeRate.Value * (1 + profitMargin / 100m);
        return Math.Round(price, 2);
    }

    /// <summary>
    /// Enriches ProductDto with S3 image URLs for detail views.
    /// Sets MainImageUrl (Large, longest-side max 800px) and gallery thumbnails (Small + Medium).
    /// </summary>
    /// <param name="dto">ProductDto to enrich</param>
    /// <param name="s3ImageService">S3 image service for URL generation</param>
    public static void EnrichDetailImages(ProductDto dto, IS3ImageService s3ImageService)
    {
        if (dto.Images is not { Count: > 0 })
            return;

        // MainImageUrl from first image (DisplayOrder == 1)
        if (dto.Images.Find(i => i.DisplayOrder == 1)?.ImageKey is { } mainKey)
        {
            dto.MainImageUrl = s3ImageService.GetImageUrls(mainKey).Large;
        }

        // All image URLs for gallery
        foreach (var img in dto.Images)
        {
            var urls = s3ImageService.GetImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.MediumUrl = urls.Medium;
            img.LargeUrl = urls.Large;
        }
    }
}
