using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.MarkUpdated;

/// <summary>
/// The "Güncellendi" switch on its own, set where the order is read — without opening the form. On, a web order is the
/// panel's from then on and the next sync leaves it; off, the web shop owns it again and the next sync rewrites it.
/// </summary>
public sealed record MarkTrackedOrderUpdatedCommand(int Id, bool Marked) : ICommand, ITenantScoped;

internal sealed class MarkTrackedOrderUpdatedCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<MarkTrackedOrderUpdatedCommand>
{
    public async Task<Result> Handle(MarkTrackedOrderUpdatedCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var marked = order.SetMarkedUpdated(request.Marked, timeProvider.GetUtcNow());
        if (marked.IsFailure)
            return marked;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
