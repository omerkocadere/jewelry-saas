using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeleteCancelReason;

/// <summary>
/// Removes a cancel reason no order holds — one added by mistake. One an order holds is refused with the count: the
/// tenant turns it off instead, and the order still reads it. The last one in use stays.
/// </summary>
public sealed record DeleteCancelReasonCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCancelReasonCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCancelReasonCommand>
{
    public async Task<Result> Handle(DeleteCancelReasonCommand request, CancellationToken cancellationToken)
    {
        var lastInUse =
            await context.OrderCancelReasons.AnyAsync(r => r.Id == request.Id && r.IsActive, cancellationToken)
            && !await context.OrderCancelReasons.AnyAsync(r => r.Id != request.Id && r.IsActive, cancellationToken);
        if (lastInUse)
            return Result.Failure(OrderTrackingErrors.LastCancelReason);

        return await OrderChoiceStore.DeleteAsync(
            context,
            context.OrderCancelReasons,
            request.Id,
            ct => context.TrackedOrders.CountAsync(o => o.CancelReasonId == request.Id, ct),
            cancellationToken
        );
    }
}
