using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SavePaymentNote;

/// <summary>
/// Adds a payment note to the tenant's list, or renames and switches one: the orders that hold it follow, they hold it
/// by id.
/// </summary>
public sealed record SavePaymentNoteCommand(int? Id, string Name, bool IsActive) : ICommand<int>, ITenantScoped;

internal sealed class SavePaymentNoteCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SavePaymentNoteCommand, int>
{
    public Task<Result<int>> Handle(SavePaymentNoteCommand request, CancellationToken cancellationToken) =>
        OrderChoiceStore.SaveAsync(
            context,
            context.OrderPaymentNotes,
            request.Id,
            request.Name,
            request.IsActive,
            OrderPaymentNote.Create,
            cancellationToken
        );
}
