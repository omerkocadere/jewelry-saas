using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

/// <summary>
/// Returns full product details for the authenticated owner by product ID.
/// Applies the global tenant filter automatically — no cross-tenant access.
/// </summary>
/// <remarks>
/// <b>Priced live, or on a basket's rate lock.</b> The product screen sends none. The counter sends its
/// basket's lock when the rate is renewed and each piece's label has to be read again on the new copy.
/// Never cacheable.
/// </remarks>
public sealed record GetProductByIdQuery(int Id, Guid? RateLockId = null) : IQuery<ProductDto>, IRateLocked;

internal sealed class GetProductByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IExchangeRateService exchangeRateService,
    ICloudFrontSigningService cfSigningService,
    ILocalizer localizer
) : IQueryHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
        // Note: TenantId filtering handled by global query filter.
        // TenantPreferredCurrency is projected via Mapster from Tenant.Settings.PreferredCurrency (SQL JOIN) —
        // no separate DB round-trip for the tenant's currency.
        var product = await context
            .Products.Where(p => p.Id == request.Id)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
            return Result.Failure<ProductDto>(ProductErrors.NotFound(request.Id));

        // SoldByUserFullName is the sale-time snapshot and stays as-is; this only asks whether the
        // seller's account still exists so the detail view can mark it. Skips the round-trip
        // entirely for an unsold product, which is most of them.
        var deletedSellers = await context.Users.DeletedIdsAsync([product.SoldByUserId], cancellationToken);
        product.SoldByUserIsDeleted = deletedSellers.Count > 0;

        // Custody, for everyone — see FillSaleAsync. The seller who may revert a sale is exactly who
        // has to be told that a piece which left on a fiş is handed back by cancelling that fiş.
        await context.FillSaleAsync(product, cancellationToken);

        var tenantCurrency = product.TenantPreferredCurrency;
        var metalRates = await exchangeRateService.GetMetalRatesAsync(tenantCurrency, cancellationToken);
        var conversionRates = await exchangeRateService.GetConversionRatesAsync(tenantCurrency, cancellationToken);

        var priceCtx = new PriceCalculationContext(metalRates, tenantCurrency, conversionRates);

        (product.Price, product.CurrencyCode) = ProductEnrichment.CalculatePrice(
            product,
            product.ProfitMargin ?? 0,
            priceCtx
        );
        ProductEnrichment.EnrichFineCost(product, product.ProfitMargin ?? 0);
        ProductEnrichment.EnrichMetalRateDisplay(product, priceCtx);
        ProductEnrichment.EnrichCategoryName(product, localizer);
        ProductEnrichment.EnrichDetailImages(product, cfSigningService);

        // Last, after every figure that needs the margin has been worked out from it.
        ProductConfidentiality.Redact(product, currentUser.CanSeeProductCost);

        // This endpoint is authenticated and protected by the global tenant filter,
        // so the product is always owned by the current tenant.
        product.IsOwner = true;

        return product;
    }
}
