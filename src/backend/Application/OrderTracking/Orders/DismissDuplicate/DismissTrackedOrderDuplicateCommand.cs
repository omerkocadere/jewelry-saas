using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.DismissDuplicate;

/// <summary>
/// "Bu mükerrer değil" on an order, or "Mükerrer uyarısını geri getir": dismissed, the order is no longer offered as a
/// possible duplicate, nor makes another order one (<see cref="Common.OrderDuplicates"/>).
/// </summary>
public sealed record DismissTrackedOrderDuplicateCommand(int Id, bool Dismissed) : ICommand, ITenantScoped;

internal sealed class DismissTrackedOrderDuplicateCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider
) : ICommandHandler<DismissTrackedOrderDuplicateCommand>
{
    public async Task<Result> Handle(DismissTrackedOrderDuplicateCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        order.DismissDuplicate(request.Dismissed, timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
