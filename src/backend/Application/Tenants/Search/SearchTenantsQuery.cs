namespace KuyumSmart.Application.Tenants.Search;

public record TenantSearchDto(int Id, string Name);

// NOTE: When CreateTenantCommand is implemented, it must also implement
// ICacheInvalidating with [CacheTags.Tenants] — otherwise new tenants
// will be invisible in this autocomplete until the cache expires.
public record SearchTenantsQuery(string? TenantName = null) : IQuery<List<TenantSearchDto>>;

internal sealed class SearchTenantsQueryHandler(IApplicationDbContext dbContext, ICacheService cacheService)
    : IQueryHandler<SearchTenantsQuery, List<TenantSearchDto>>
{
    private const string CacheKey = "tenants:all";
    private static readonly string[] Tags = [CacheTags.Tenants];

    // AutoComplete should never overwhelm the dropdown; the cache holds the full list
    // and this cap is applied only to what is returned to the caller.
    private const int MaxResults = 20;

    public async Task<Result<List<TenantSearchDto>>> Handle(
        SearchTenantsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Load the full tenant list once and cache it. Subsequent requests are served from
        // memory — no DB call. Invalidated automatically when UpdateTenantCommand or
        // DeleteTenantCommand executes (both implement ICacheInvalidating with CacheTags.Tenants).
        var all = await cacheService.GetOrCreateAsync(
            CacheKey,
            async ct =>
                await dbContext
                    .Tenants.AsNoTracking()
                    .OrderBy(t => t.Name)
                    .Select(t => new TenantSearchDto(t.Id, t.Name))
                    .ToListAsync(ct),
            Tags,
            cancellationToken: cancellationToken
        );

        if (string.IsNullOrWhiteSpace(request.TenantName))
            return Result.Success(all.Take(MaxResults).ToList());

        var term = request.TenantName.Trim();
        var filtered = all.Where(t => t.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Take(MaxResults)
            .ToList();

        return Result.Success(filtered);
    }
}
