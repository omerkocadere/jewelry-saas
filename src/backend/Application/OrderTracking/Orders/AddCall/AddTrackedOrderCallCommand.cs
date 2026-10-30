using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.AddCall;

/// <summary>
/// The tenant called the customer about the order: what was said, and what becomes of the order's call-back — closed,
/// left as it is, or set to <see cref="CallBackOn"/> (only then read). One request, so the call and its call-back
/// land together or not at all.
/// </summary>
public sealed record AddTrackedOrderCallCommand(int OrderId, string? Note, CallBackChoice After, DateOnly? CallBackOn)
    : ICommand,
        ITenantScoped;

internal sealed class AddTrackedOrderCallCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<AddTrackedOrderCallCommand>
{
    public async Task<Result> Handle(AddTrackedOrderCallCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var recorded = order.RecordCall(request.Note, request.After, request.CallBackOn, timeProvider.GetUtcNow());
        if (recorded.IsFailure)
            return recorded;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
