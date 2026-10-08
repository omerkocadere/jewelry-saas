using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.AddCounterpartyNote;

/// <summary>Records one conversation with a customer.</summary>
/// <remarks>
/// The thing a jeweler otherwise keeps in their head — "geldi, 22 ayar bilezik baktı, fiyat bekliyor"
/// — and loses when the person who spoke to them is off that day. Who wrote it and when come from the
/// audit stamps; nothing here is edited afterwards, because a conversation is a fact about the past.
/// </remarks>
public sealed record AddCounterpartyNoteCommand(int CounterpartyId, CounterpartyNoteKind Kind, string Body)
    : ICommand<int>,
        ITenantScoped;

internal sealed class AddCounterpartyNoteCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<AddCounterpartyNoteCommand, int>
{
    public async Task<Result<int>> Handle(AddCounterpartyNoteCommand request, CancellationToken cancellationToken)
    {
        var visible = await CounterpartyAccess.EnsureVisibleAsync(context, currentUser, request.CounterpartyId, cancellationToken);
        if (visible.IsFailure)
            return Result.Failure<int>(visible.Error);

        var note = new CounterpartyNote
        {
            CounterpartyId = request.CounterpartyId,
            Kind = request.Kind,
            Body = request.Body.Trim(),
        };

        context.CounterpartyNotes.Add(note);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(note.Id);
    }
}
