using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetByShortCode;

public sealed record GetProductByShortCodeQuery(string ShortCode) : IQuery<ProductDto>;

internal sealed class GetProductByShortCodeQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetProductByShortCodeQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(
        GetProductByShortCodeQuery request,
        CancellationToken cancellationToken
    )
    {
        var products = await context
            .Set<ProductDto>()
            .FromSql($"EXEC API_GetUrunByShortCode {request.ShortCode}")
            .ToListAsync(cancellationToken);

        return products.Count switch
        {
            0 => Result.Failure<ProductDto>(ProductErrors.NotFound),
            1 => Result.Success(products[0]),
            _ => Result.Failure<ProductDto>(ProductErrors.MultipleFound),
        };
    }
}
