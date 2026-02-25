using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.GetCategories;

public sealed record GetCategoriesQuery : IQuery<List<CategoryDto>>, ICacheableQuery
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.Categories];
}

internal sealed class GetCategoriesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCategoriesQuery, List<CategoryDto>>
{
    public async Task<Result<List<CategoryDto>>> Handle(GetCategoriesQuery request, CancellationToken cancellationToken)
    {
        var categories = await context
            .Categories.OrderBy(s => s.DisplayOrder)
            .ProjectToListAsync<CategoryDto>(cancellationToken);

        return Result.Success(categories);
    }
}
