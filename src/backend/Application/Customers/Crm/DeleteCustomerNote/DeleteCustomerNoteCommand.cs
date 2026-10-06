using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Crm.DeleteCustomerNote;

/// <summary>Soft-deletes a conversation note — a typo, or a note left on the wrong card.</summary>
public sealed record DeleteCustomerNoteCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCustomerNoteCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<DeleteCustomerNoteCommand>
{
    public async Task<Result> Handle(DeleteCustomerNoteCommand request, CancellationToken cancellationToken)
    {
        // Keyed by the note's own id, so the card rule is asked of the note's card — see CustomerAccess.
        // A note on a card the caller may not see is not found, like the card.
        var visibleCards = context.Customers.VisibleTo(currentUser);

        var note = await context.CustomerNotes.FirstOrDefaultAsync(
            n => n.Id == request.Id && visibleCards.Any(c => c.Id == n.CustomerId),
            cancellationToken
        );

        if (note is null)
            return Result.Failure(CustomerErrors.NoteNotFound(request.Id));

        context.CustomerNotes.Remove(note);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
