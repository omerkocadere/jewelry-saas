using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.CustomerTags.Common;

namespace KuyumSmart.Application.CustomerTags.GetCustomerTags;

/// <summary>
/// The tenant's labels for its cards, with how many cards carry each.
/// </summary>
/// <remarks>
/// Deliberately not cached. The names would keep, but every row carries a count, and a count that
/// outlives the card it counted — one deleted, one tagged a minute ago — reads as a label held by
/// something nobody can find. The table is a handful of rows, so a fresh read is cheaper than the
/// questions a stale one raises.
/// </remarks>
public sealed record GetCustomerTagsQuery : IQuery<List<CustomerTagDto>>, ITenantScoped;

internal sealed class GetCustomerTagsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCustomerTagsQuery, List<CustomerTagDto>>
{
    public async Task<Result<List<CustomerTagDto>>> Handle(
        GetCustomerTagsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Counted through the cards, never the join rows: a deleted card keeps its rows, and a label
        // is carried only by the cards the reader can still open — which for a seller leaves the
        // suppliers out, as every other read of a card does (CustomerAccess).
        var counts = await context
            .Customers.VisibleTo(currentUser)
            .SelectMany(c => c.TagLinks)
            .GroupBy(l => l.CustomerTagId)
            .Select(g => new { TagId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.TagId, g => g.Count, cancellationToken);

        var tags = await context
            .CustomerTags.AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Color,
            })
            .ToListAsync(cancellationToken);

        return Result.Success(
            tags.ConvertAll(t => new CustomerTagDto(t.Id, t.Name, t.Color, counts.GetValueOrDefault(t.Id)))
        );
    }
}
