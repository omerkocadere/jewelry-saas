using System.Globalization;
using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.GetCategories;

public sealed record GetCategoriesQuery : IQuery<List<CategoryDto>>, ICacheableQuery
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.Categories];

    // Include the active culture in the cache key so each language gets its own
    // cache entry. Without this, the first response language would be served to
    // all subsequent callers regardless of their Accept-Language header.
    string ICacheableQuery.CacheKey => $"GetCategoriesQuery:{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}";
}

internal sealed class GetCategoriesQueryHandler(IApplicationDbContext context, ILocalizer localizer)
    : IQueryHandler<GetCategoriesQuery, List<CategoryDto>>
{
    public async Task<Result<List<CategoryDto>>> Handle(GetCategoriesQuery request, CancellationToken cancellationToken)
    {
        // ThenBy(Code) is a stable tiebreaker: DisplayOrder is not unique (defaults to 0), so ordering by it
        // alone would return categories with equal DisplayOrder in a database-nondeterministic order that can
        // reshuffle between requests. Code is unique, so it pins a deterministic order within each display group.
        var categories = await context
            .Categories.OrderBy(s => s.DisplayOrder)
            .ThenBy(s => s.Code)
            .ProjectToListAsync<CategoryDto>(cancellationToken);

        // Localize Name and Description using Accept-Language-aware resource lookup.
        // Falls back to the database value if no translation key is found.
        var localized = categories.ConvertAll(c =>
            c with
            {
                Name = localizer[$"Category.{c.Code}.Name", c.Name],
                Description = c.Description is null ? null : localizer[$"Category.{c.Code}.Description", c.Description],
            }
        );

        return Result.Success(localized);
    }
}
