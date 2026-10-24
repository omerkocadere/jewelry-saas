using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;

/// <summary>
/// A WhatsApp order's payment, changed in the drawer where it is read: how the customer pays, and whether the money is
/// in — "Havale bekleniyor", then "geldi". A web order's payment is the web shop's.
/// </summary>
public sealed record UpdateTrackedOrderPaymentCommand(
    int Id,
    OrderPaymentMethod? PaymentMethod,
    OrderPaymentStatus? PaymentStatus
) : ICommand, ITenantScoped;

internal sealed class UpdateTrackedOrderPaymentCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<UpdateTrackedOrderPaymentCommand>
{
    public async Task<Result> Handle(UpdateTrackedOrderPaymentCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var changed = order.ChangePayment(request.PaymentMethod, request.PaymentStatus, timeProvider.GetUtcNow());
        if (changed.IsFailure)
            return changed;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
