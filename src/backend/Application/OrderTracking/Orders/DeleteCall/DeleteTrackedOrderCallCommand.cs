using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.DeleteCall;

/// <summary>
/// "Aramayı sil": a call logged by mistake is taken out, with the step of the timeline that repeated its note. Only by the
/// one who logged it or the tenant's owner; there is no edit — delete it and log it again. The order's call-back day stays
/// as it is.
/// </summary>
public sealed record DeleteTrackedOrderCallCommand(int OrderId, int CallId) : ICommand, ITenantScoped;

internal sealed class DeleteTrackedOrderCallCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<DeleteTrackedOrderCallCommand>
{
    public async Task<Result> Handle(DeleteTrackedOrderCallCommand request, CancellationToken cancellationToken)
    {
        var order = await context
            .TrackedOrders.Include(o => o.Calls)
            .Include(o => o.Events)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var call = order.Calls.FirstOrDefault(c => c.Id == request.CallId);
        if (call is null)
            return Result.Failure(OrderTrackingErrors.CallNotFound);
        if (!currentUser.MayDelete(call))
            return Result.Failure(OrderTrackingErrors.CallNotYours);

        var deleted = order.DeleteCall(call, timeProvider.GetUtcNow());
        if (deleted.IsFailure)
            return deleted;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
