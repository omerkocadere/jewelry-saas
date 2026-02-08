using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetDemoByShortCode;

/// <summary>
/// Query to get a product by ShortCode from the demo tenant (TenantId = 1).
/// This endpoint is public (no authentication required) for showcase purposes.
/// </summary>
public sealed record GetDemoProductByShortCodeQuery(string ShortCode) : IQuery<ProductDto>;

internal sealed class GetDemoProductByShortCodeQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService
) : IQueryHandler<GetDemoProductByShortCodeQuery, ProductDto>
{
    /// <summary>
    /// Demo tenant ID - hardcoded for public showcase endpoint.
    /// </summary>
    private const int DemoTenantId = 1;

    public async Task<Result<ProductDto>> Handle(
        GetDemoProductByShortCodeQuery request,
        CancellationToken cancellationToken
    )
    {
        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();

        if (rateResult.IsFailure)
        {
            return Result.Failure<ProductDto>(rateResult.Error);
        }

        var exchangeRate = rateResult.Value;

        // Query product from DEMO tenant only (TenantId = 1)
        // IgnoreQueryFilters bypasses tenant isolation - we manually filter to demo tenant
        var product = await context
            .Products.IgnoreQueryFilters()
            .Where(p => p.ShortCode == request.ShortCode && p.TenantId == DemoTenantId && !p.IsDeleted)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
        {
            return Result.Failure<ProductDto>(ProductErrors.GetByShortCodeDemoNotFound);
        }

        // Set calculated properties
        product.ExchangeRate = exchangeRate;
        // Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
        product.Price = product.Cost * product.WeightInGrams * exchangeRate * (1 + product.ProfitMargin / 100);

        return product;
    }
}
