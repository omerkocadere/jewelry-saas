namespace KuyumSmart.Application.Products.Search;

public record ProductSearchDto(int Id, string Code, string? ProductName, int ImageCount);

/// <summary>
/// Returns up to 10 products in the current tenant matching the search term, with each
/// product's current image count. Used by the AI Studio "link asset to product" autocomplete.
/// </summary>
/// <remarks>
/// <para><b>A tenant's search, closed to the platform.</b> Its one caller is the link dialog, and linking an asset
/// to a product is a tenant's write (<c>CanManageStorePolicy</c>): the platform's library offers no link, so a
/// platform admin standing in no tenant has nothing to search for. Scoped by the tenant filter.</para>
///
/// <para>No caching — same rationale as SearchUsersQuery: results are capped via a fast DB query, and
/// product image counts change on every upload, making cache invalidation not worth the complexity.</para>
/// </remarks>
public record SearchProductsQuery(string? Term = null) : IQuery<List<ProductSearchDto>>, ITenantScoped;

internal sealed class SearchProductsQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<SearchProductsQuery, List<ProductSearchDto>>
{
    private const int MaxResults = 10;

    public async Task<Result<List<ProductSearchDto>>> Handle(
        SearchProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        var term = request.Term?.Trim();

        var query = dbContext
            .Products.WhereIf(
                term,
                p => p.Code.Contains(term!) || (p.ProductName != null && p.ProductName.Contains(term!))
            )
            .OrderBy(p => p.Code)
            .Take(MaxResults)
            .Select(p => new ProductSearchDto(p.Id, p.Code, p.ProductName, p.Images.Count));

        var results = await query.ToListAsync(cancellationToken);
        return Result.Success(results);
    }
}
