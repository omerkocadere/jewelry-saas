using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

public sealed record GetProductByIdQuery(int Id) : IQuery<ProductDto>;

internal sealed class GetProductByIdQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService
) : IQueryHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        var exchangeRate = rateResult.IsSuccess ? rateResult.Value : (decimal?)null;

        // Query product with all navigation properties
        // Note: TenantId filtering handled by global query filter
        var product = await context
            .Products.Where(p => p.Id == request.Id)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
        {
            return Result.Failure<ProductDto>(ProductErrors.GetByIdNotFound);
        }

        // Set calculated properties
        if (exchangeRate.HasValue)
        {
            product.ExchangeRate = exchangeRate.Value;
            // Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
            product.Price =
                product.Cost * product.WeightInGrams * exchangeRate.Value * (1 + product.ProfitMargin / 100);
        }
        else
        {
            product.ExchangeRate = 0;
            product.Price = 0;
        }

        // Enrich with S3 image URLs
        if (product.Images != null && product.Images.Count != 0)
        {
            // Set MainImageUrl to Large for detail view
            var mainImage = product.Images.FirstOrDefault(i => i.DisplayOrder == 1);
            if (mainImage != null)
            {
                product.MainImageUrl = s3ImageService.GetImageUrls(mainImage.ImageKey).Large;
            }
            // Populate full Image objects if they exist (fix for empty URLs in Images array)
            foreach (var img in product.Images)
            {
                var urls = s3ImageService.GetImageUrls(img.ImageKey);
                img.SmallUrl = urls.Small;
                img.MediumUrl = urls.Medium;
                // Large and Original are not needed for list view, kept null to reduce payload
            }
        }

        return Result.Success(product);
    }
}
