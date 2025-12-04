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
        var product = await context.Products.FirstOrDefaultAsync(
            p => p.ShortCode == request.ShortCode && p.TenantId == DemoTenantId,
            cancellationToken
        );

        if (product is null)
        {
            return Result.Failure<ProductDto>(ProductErrors.NotFound);
        }

        // Map entity to DTO (Mapster handles simple properties)
        var dto = product.Adapt<ProductDto>();

        // Set calculated properties
        dto.ExchangeRate = exchangeRate;
        dto.Price = product.UnitPrice * exchangeRate;

        return dto;
    }
}
