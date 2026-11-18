using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeletePaymentNote;

/// <summary>
/// Removes a payment note no order holds — one added by mistake. One an order holds is refused with the count: the
/// tenant turns it off instead, and the order still reads it.
/// </summary>
public sealed record DeletePaymentNoteCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeletePaymentNoteCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeletePaymentNoteCommand>
{
    public Task<Result> Handle(DeletePaymentNoteCommand request, CancellationToken cancellationToken) =>
        OrderChoiceStore.DeleteAsync(
            context,
            context.OrderPaymentNotes,
            request.Id,
            ct => context.TrackedOrders.CountAsync(o => o.PaymentNoteId == request.Id, ct),
            cancellationToken
        );
}
