using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

/// <summary>
/// Returns full product details for the authenticated owner by product ID.
/// Applies the global tenant filter automatically — no cross-tenant access.
/// </summary>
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
        // Note: TenantId filtering handled by global query filter.
        // TenantPreferredCurrency is projected via Mapster from Tenant.PreferredCurrency (SQL JOIN) —
        // no separate DB round-trip for the tenant's currency.
        var product = await context
            .Products.Where(p => p.Id == request.Id)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
            return Result.Failure<ProductDto>(ProductErrors.GetByIdNotFound);

        var tenantCurrency = product.TenantPreferredCurrency;
        var metalRates = await exchangeRateService.GetMetalRatesAsync(tenantCurrency, cancellationToken);
        var fiatConversionRates = await exchangeRateService.GetFiatConversionRatesAsync(
            [DisplayCurrency.TRY, DisplayCurrency.USD, DisplayCurrency.EUR],
            cancellationToken
        );

        var priceCtx = new PriceCalculationContext(
            metalRates.Gold,
            metalRates.Silver,
            tenantCurrency,
            fiatConversionRates
        );

        (product.Price, product.CurrencyCode) = ProductEnrichment.CalculatePrice(
            product,
            product.ProfitMargin ?? 0,
            priceCtx
        );
        ProductEnrichment.EnrichMetalRateDisplay(product, priceCtx);
        ProductEnrichment.EnrichCategoryName(product, localizer);
        ProductEnrichment.EnrichDetailImages(product, s3ImageService);

        return product;
    }
}
