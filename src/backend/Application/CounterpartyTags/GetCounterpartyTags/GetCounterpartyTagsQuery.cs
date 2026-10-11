using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CounterpartyTags.Common;

namespace KuyumSmart.Application.CounterpartyTags.GetCounterpartyTags;

/// <summary>
/// The tenant's labels for its cards, with how many cards carry each.
/// </summary>
/// <remarks>
/// Deliberately not cached. The names would keep, but every row carries a count, and a count that
/// outlives the card it counted — one deleted, one tagged a minute ago — reads as a label held by
/// something nobody can find. The table is a handful of rows, so a fresh read is cheaper than the
/// questions a stale one raises.
/// </remarks>
public sealed record GetCounterpartyTagsQuery : IQuery<List<CounterpartyTagDto>>, ITenantScoped;

internal sealed class GetCounterpartyTagsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartyTagsQuery, List<CounterpartyTagDto>>
{
    public async Task<Result<List<CounterpartyTagDto>>> Handle(
        GetCounterpartyTagsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Counted through the cards, never the join rows: a deleted card keeps its rows, and a label
        // is carried only by the cards the reader can still open — which for a seller leaves the
        // suppliers out, as every other read of a card does (CounterpartyAccess).
        var visible = context.Counterparties.VisibleTo(currentUser);

        // One read: each label with the count of the cards that carry it. A card carries a label once
        // (the link's key is the pair), so counting cards and counting their links are the same number.
        return await context
            .CounterpartyTags.AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new CounterpartyTagDto(
                t.Id,
                t.Name,
                t.Color,
                visible.Count(c => c.TagLinks.Any(l => l.CounterpartyTagId == t.Id))
            ))
            .ToListAsync(cancellationToken);
    }
}
