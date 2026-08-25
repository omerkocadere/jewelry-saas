using KuyumSmart.Application.CustomerTags.Common;

namespace KuyumSmart.Application.CustomerTags.GetCustomerTags;

/// <summary>
/// The tenant's customer labels, with how many customers carry each.
/// </summary>
/// <remarks>
/// Cacheable: a shop defines a handful of these once and then reads them on every customer list,
/// every filter panel and every chip editor.
/// </remarks>
public sealed record GetCustomerTagsQuery : IQuery<List<CustomerTagDto>>, ICacheableQuery, ITenantScoped
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.CustomerTags];
}

internal sealed class GetCustomerTagsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCustomerTagsQuery, List<CustomerTagDto>>
{
    public async Task<Result<List<CustomerTagDto>>> Handle(
        GetCustomerTagsQuery request,
        CancellationToken cancellationToken
    )
    {
        var tags = await context
            .CustomerTags.AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new CustomerTagDto(t.Id, t.Name, t.Color, t.Links.Count))
            .ToListAsync(cancellationToken);

        return Result.Success(tags);
    }
}
