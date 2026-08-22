using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Crm.DeleteCustomerNote;

/// <summary>Soft-deletes a conversation note — a typo, or a note left on the wrong card.</summary>
public sealed record DeleteCustomerNoteCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCustomerNoteCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCustomerNoteCommand>
{
    public async Task<Result> Handle(DeleteCustomerNoteCommand request, CancellationToken cancellationToken)
    {
        var note = await context.CustomerNotes.FirstOrDefaultAsync(n => n.Id == request.Id, cancellationToken);

        if (note is null)
            return Result.Failure(CustomerErrors.NoteNotFound(request.Id));

        context.CustomerNotes.Remove(note);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
