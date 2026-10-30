using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.SetCallBack;

/// <summary>
/// The tenant sets the day to call the customer again, or moves it, without logging a call — with a line on why, if
/// it has one. The order has one call-back: this is it, in place, and the note moves with the day (none sent: none kept).
/// </summary>
public sealed record SetTrackedOrderCallBackCommand(int Id, DateOnly CallBackOn, string? Note) : ICommand, ITenantScoped;

internal sealed class SetTrackedOrderCallBackCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<SetTrackedOrderCallBackCommand>
{
    public async Task<Result> Handle(SetTrackedOrderCallBackCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        order.SetCallBack(request.CallBackOn, request.Note, timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
