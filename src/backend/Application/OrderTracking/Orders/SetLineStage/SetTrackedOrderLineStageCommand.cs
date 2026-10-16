using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.SetLineStage;

/// <summary>Moves one piece of an order to a production stage — "P18", "Sevke hazır" — or clears it.</summary>
public sealed record SetTrackedOrderLineStageCommand(int OrderId, int LineId, int? StageId) : ICommand, ITenantScoped;

internal sealed class SetTrackedOrderLineStageCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<SetTrackedOrderLineStageCommand>
{
    public async Task<Result> Handle(SetTrackedOrderLineStageCommand request, CancellationToken cancellationToken)
    {
        var order = await context
            .TrackedOrders.Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        string? stageName = null;
        if (request.StageId is { } stageId)
        {
            // A retired stage keeps the lines already on it, and takes no new ones.
            stageName = await context
                .ProductionStages.Where(s => s.Id == stageId && s.IsActive)
                .Select(s => s.Name)
                .FirstOrDefaultAsync(cancellationToken);
            if (stageName is null)
                return Result.Failure(OrderTrackingErrors.StageNotFound);
        }

        var set = order.SetLineStage(request.LineId, request.StageId, stageName, timeProvider.GetUtcNow());
        if (set.IsFailure)
            return set;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
