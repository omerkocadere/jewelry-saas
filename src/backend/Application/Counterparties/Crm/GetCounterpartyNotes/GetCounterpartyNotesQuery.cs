using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Counterparties.Common;

namespace KuyumSmart.Application.Counterparties.Crm.GetCounterpartyNotes;

/// <summary>One customer's conversation history, newest first.</summary>
public sealed record GetCounterpartyNotesQuery : QueryParamsBase, IQuery<PaginatedList<CounterpartyNoteDto>>, ITenantScoped
{
    public int CounterpartyId { get; init; }
}

internal sealed class GetCounterpartyNotesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartyNotesQuery, PaginatedList<CounterpartyNoteDto>>
{
    public async Task<Result<PaginatedList<CounterpartyNoteDto>>> Handle(
        GetCounterpartyNotesQuery request,
        CancellationToken cancellationToken
    )
    {
        // The notes never touch the card itself, so the card rule is asked first — see CounterpartyAccess.
        var visible = await CounterpartyAccess.EnsureVisibleAsync(context, currentUser, request.CounterpartyId, cancellationToken);
        if (visible.IsFailure)
            return Result.Failure<PaginatedList<CounterpartyNoteDto>>(visible.Error);

        var page = await context
            .CounterpartyNotes.AsNoTracking()
            .Where(n => n.CounterpartyId == request.CounterpartyId)
            .OrderByDescending(n => n.Created)
            .Select(n => new
            {
                n.Id,
                n.Kind,
                n.Body,
                n.Created,
                n.CreatedBy,
            })
            .PageByAsync(request, cancellationToken);

        // Resolved after paging, against a user query that lifts the soft-delete filter: a note whose
        // author has since left the shop still has to say who wrote it.
        var authors = await context.Users.ResolveAsync(page.Items.Select(n => n.CreatedBy), cancellationToken);

        return Result.Success(
            page.Map(n =>
            {
                var author = authors.GetOrNull(n.CreatedBy);

                return new CounterpartyNoteDto(
                    n.Id,
                    n.Kind,
                    n.Body,
                    n.Created,
                    n.CreatedBy,
                    author?.DisplayName,
                    author?.IsDeleted ?? false
                );
            })
        );
    }
}
