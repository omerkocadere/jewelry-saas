using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.DeleteCounterpartyNote;

/// <summary>Soft-deletes a conversation note — a typo, or a note left on the wrong card.</summary>
public sealed record DeleteCounterpartyNoteCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCounterpartyNoteCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<DeleteCounterpartyNoteCommand>
{
    public async Task<Result> Handle(DeleteCounterpartyNoteCommand request, CancellationToken cancellationToken)
    {
        // Keyed by the note's own id, so the card rule is asked of the note's card — see CounterpartyAccess.
        // A note on a card the caller may not see is not found, like the card.
        var visibleCards = context.Counterparties.VisibleTo(currentUser);

        var note = await context.CounterpartyNotes.FirstOrDefaultAsync(
            n => n.Id == request.Id && visibleCards.Any(c => c.Id == n.CounterpartyId),
            cancellationToken
        );

        if (note is null)
            return Result.Failure(CounterpartyErrors.NoteNotFound(request.Id));

        context.CounterpartyNotes.Remove(note);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
