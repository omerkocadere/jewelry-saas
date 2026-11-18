using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CancelCallBack;

/// <summary>
/// The tenant gives up calling the customer back: the day a call planned is taken off, and the order leaves "Aranacaklar".
/// The calls already logged stay.
/// </summary>
public sealed record CancelTrackedOrderCallBackCommand(int Id) : ICommand, ITenantScoped;

internal sealed class CancelTrackedOrderCallBackCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<CancelTrackedOrderCallBackCommand>
{
    public async Task<Result> Handle(CancelTrackedOrderCallBackCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        order.CancelCallBack(timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
