using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetByShortCode;

public sealed record GetProductByShortCodeQuery(string ShortCode) : IQuery<ProductDto>;

internal sealed class GetProductByShortCodeQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService
) : IQueryHandler<GetProductByShortCodeQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(
        GetProductByShortCodeQuery request,
        CancellationToken cancellationToken
    )
    {
        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync(cancellationToken);

        if (rateResult.IsFailure)
        {
            return Result.Failure<ProductDto>(rateResult.Error);
        }

        var exchangeRate = rateResult.Value;

        // Query product with tenant included
        var product = await context
            .Products.Include(p => p.Tenant)
            .FirstOrDefaultAsync(p => p.ShortCode == request.ShortCode, cancellationToken);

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
