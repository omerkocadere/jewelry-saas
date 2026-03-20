using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

public sealed record GetProductByIdQuery(int Id) : IQuery<ProductDto>;

internal sealed class GetProductByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService,
    ILocalizer localizer,
    ILogger<GetProductByIdQueryHandler> logger
) : IQueryHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
        var displayCurrency = await context.GetDisplayCurrencyAsync(currentUser.TenantId, cancellationToken);
        var (goldRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
            displayCurrency,
            logger,
            cancellationToken
        );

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

        // ProfitMargin is guaranteed non-null here: the entity field is non-nullable decimal
        // and Mapster maps it to decimal? without ever producing null.
        (product.Price, product.CurrencyCode) = ProductEnrichment.CalculateDisplayPrice(
            product.WorkmanshipRate,
            product.Purity,
            product.NetWeight,
            goldRate,
            product.ProfitMargin ?? 0,
            displayCurrency,
            currencyRate
        );
        product.GoldRateDisplay = goldRate.HasValue
            ? ProductEnrichment.ConvertToDisplayCurrency(goldRate.Value, displayCurrency, currencyRate).Price
            : null;
        product.CategoryName = localizer[$"Category.{product.CategoryCode}.Name", product.CategoryName];

        // Enrich with S3 image URLs
        ProductEnrichment.EnrichDetailImages(product, s3ImageService);

        return Result.Success(product);
    }
}
