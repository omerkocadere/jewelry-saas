using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Crm.AddCustomerNote;

/// <summary>Records one conversation with a customer.</summary>
/// <remarks>
/// The thing a jeweler otherwise keeps in their head — "geldi, 22 ayar bilezik baktı, fiyat bekliyor"
/// — and loses when the person who spoke to them is off that day. Who wrote it and when come from the
/// audit stamps; nothing here is edited afterwards, because a conversation is a fact about the past.
/// </remarks>
public sealed record AddCustomerNoteCommand(int CustomerId, CustomerNoteKind Kind, string Body)
    : ICommand<int>,
        ITenantScoped;

internal sealed class AddCustomerNoteCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<AddCustomerNoteCommand, int>
{
    public async Task<Result<int>> Handle(AddCustomerNoteCommand request, CancellationToken cancellationToken)
    {
        var visible = await CustomerAccess.EnsureVisibleAsync(context, currentUser, request.CustomerId, cancellationToken);
        if (visible.IsFailure)
            return Result.Failure<int>(visible.Error);

        var note = new CustomerNote
        {
            CustomerId = request.CustomerId,
            Kind = request.Kind,
            Body = request.Body.Trim(),
        };

        context.CustomerNotes.Add(note);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(note.Id);
    }
}
