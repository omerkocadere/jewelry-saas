using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.AddCall;

/// <summary>The shop called the customer about the order: what was said, and when to call again.</summary>
public sealed record AddTrackedOrderCallCommand(
    int OrderId,
    DateTimeOffset? CalledAt,
    string? Note,
    DateOnly? CallBackOn
) : ICommand, ITenantScoped;

internal sealed class AddTrackedOrderCallCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<AddTrackedOrderCallCommand>
{
    public async Task<Result> Handle(AddTrackedOrderCallCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var now = timeProvider.GetUtcNow();
        order.RecordCall(request.CalledAt ?? now, request.Note, request.CallBackOn, now);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
