using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;

/// <summary>How many of the ticked pieces moved, and how many were passed over — a cancelled order's.</summary>
public sealed record SetLinesStageResult(int Moved, int Skipped);

/// <summary>
/// The list's "tick and set": pieces of any orders moved to one production stage — "P18" — or cleared, at once. Each
/// order records one step for its pieces; a cancelled order has its pieces passed over and counted, never a reason to
/// refuse the rest. An order whose parcel has left takes the stage like an open one.
/// </summary>
public sealed record SetTrackedOrderLinesStageCommand(IReadOnlyList<int> LineIds, int? StageId)
    : ICommand<SetLinesStageResult>,
        ITenantScoped;

internal sealed class SetTrackedOrderLinesStageCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<SetTrackedOrderLinesStageCommand, SetLinesStageResult>
{
    public async Task<Result<SetLinesStageResult>> Handle(
        SetTrackedOrderLinesStageCommand request,
        CancellationToken cancellationToken
    )
    {
        var stageName = await ProductionStageLookup.ActiveNameAsync(context, request.StageId, cancellationToken);
        if (stageName.IsFailure)
            return Result.Failure<SetLinesStageResult>(stageName.Error);

        var ids = request.LineIds.ToHashSet();
        var orders = await context
            .TrackedOrders.Include(o => o.Lines)
            .Where(o => o.Lines.Any(l => ids.Contains(l.Id)))
            // A stage is the piece's own: its choices are neither read nor written here, so they are left in the database.
            .IgnoreAutoIncludes()
            .ToListAsync(cancellationToken);
        if (orders.Count == 0)
            return Result.Failure<SetLinesStageResult>(OrderTrackingErrors.OrderNotFound);

        var now = timeProvider.GetUtcNow();
        var moved = 0;
        foreach (var order in orders)
        {
            var mine = order.Lines.Where(l => ids.Contains(l.Id)).Select(l => l.Id).ToList();
            var set = order.SetLinesStage(mine, request.StageId, stageName.Value, now);
            // A piece already at the stage is no move and no skip: it is where it was asked to be.
            if (set.IsSuccess)
                moved += mine.Count;
        }

        await context.SaveChangesAsync(cancellationToken);
        // What the tenant filter hid, and a cancelled order's pieces, were not moved.
        return new SetLinesStageResult(moved, ids.Count - moved);
    }
}
