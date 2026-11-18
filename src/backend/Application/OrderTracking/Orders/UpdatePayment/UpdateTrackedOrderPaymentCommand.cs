using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;

/// <summary>
/// An order's payment, changed in the drawer where it is read: how the customer pays, and whether the money is in —
/// "Havale bekleniyor", then "geldi". On a web order a change marks it "Güncellendi", so the next sync leaves it.
/// </summary>
/// <param name="RemainingCollection">
/// What is left to collect at the door of a WhatsApp order paid by bank transfer; none keeps what the order holds (0 when
/// it has just become a transfer).
/// </param>
public sealed record UpdateTrackedOrderPaymentCommand(
    int Id,
    OrderPaymentMethod? PaymentMethod,
    OrderPaymentStatus? PaymentStatus,
    decimal? RemainingCollection = null
) : ICommand, ITenantScoped;

internal sealed class UpdateTrackedOrderPaymentCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<UpdateTrackedOrderPaymentCommand>
{
    public async Task<Result> Handle(UpdateTrackedOrderPaymentCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var changed = order.ChangePayment(
            request.PaymentMethod,
            request.PaymentStatus,
            timeProvider.GetUtcNow(),
            request.RemainingCollection
        );
        if (changed.IsFailure)
            return changed;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
