using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

public sealed record GetProductByIdQuery(int Id) : IQuery<ProductDto>;

internal sealed class GetProductByIdQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService,
    ILocalizer localizer
) : IQueryHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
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

        // Price calculation
        product.ExchangeRate = exchangeRate ?? 0;
        product.Price = ProductEnrichment.CalculatePrice(
            product.Cost,
            product.WeightInGrams,
            exchangeRate,
            product.ProfitMargin
        );
        product.CategoryName = localizer[$"Category.{product.CategoryCode}.Name", product.CategoryName];

        // Enrich with S3 image URLs
        ProductEnrichment.EnrichDetailImages(product, s3ImageService);

        return Result.Success(product);
    }
}
