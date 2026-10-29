using KuyumSmart.Application.OrderTracking.Common;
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
            // A stage is the piece's own: its choices are neither read nor written here, so they are left in the database.
            .IgnoreAutoIncludes()
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var stageName = await ProductionStageLookup.ActiveNameAsync(context, request.StageId, cancellationToken);
        if (stageName.IsFailure)
            return stageName;

        var set = order.SetLineStage(request.LineId, request.StageId, stageName.Value, timeProvider.GetUtcNow());
        if (set.IsFailure)
            return set;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
