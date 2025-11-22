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
        // Stored procedure returns result set - need to materialize first with ToListAsync
        // Cannot use FirstOrDefaultAsync directly on FromSql (non-composable SQL)
        var products = await context
            .Products.FromSql($"EXECUTE API_GetUrunByShortCode {request.ShortCode}")
            .ToListAsync(cancellationToken);

        var product = products.FirstOrDefault();

        if (product == null)
        {
            return Result.Failure<ProductDto>(ProductErrors.NotFound);
        }

        return product.Adapt<ProductDto>();
    }
}
