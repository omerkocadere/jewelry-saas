using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Customers.Common;

namespace KuyumSmart.Application.Customers.Crm.GetCustomerNotes;

/// <summary>One customer's conversation history, newest first.</summary>
public sealed record GetCustomerNotesQuery : QueryParamsBase, IQuery<PaginatedList<CustomerNoteDto>>, ITenantScoped
{
    public int CustomerId { get; init; }
}

internal sealed class GetCustomerNotesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCustomerNotesQuery, PaginatedList<CustomerNoteDto>>
{
    public async Task<Result<PaginatedList<CustomerNoteDto>>> Handle(
        GetCustomerNotesQuery request,
        CancellationToken cancellationToken
    )
    {
        // The notes never touch the card itself, so the card rule is asked first — see CustomerAccess.
        var visible = await CustomerAccess.EnsureVisibleAsync(context, currentUser, request.CustomerId, cancellationToken);
        if (visible.IsFailure)
            return Result.Failure<PaginatedList<CustomerNoteDto>>(visible.Error);

        var page = await context
            .CustomerNotes.AsNoTracking()
            .Where(n => n.CustomerId == request.CustomerId)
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

                return new CustomerNoteDto(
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
