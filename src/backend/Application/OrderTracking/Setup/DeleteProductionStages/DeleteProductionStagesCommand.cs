using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStages;

/// <summary>
/// Deletes production stages, in use or not: the pieces on them keep the stage's name
/// (<see cref="TrackedOrderLine.RetiredStageName"/>). Quiet — no history line is written and no order's last activity
/// moves, so hundreds of old orders do not read as touched today. Answers how many stages went.
/// </summary>
public sealed record DeleteProductionStagesCommand(IReadOnlyList<int> StageIds) : ICommand<int>, ITenantScoped;

internal sealed class DeleteProductionStagesCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteProductionStagesCommand, int>
{
    public Task<Result<int>> Handle(DeleteProductionStagesCommand request, CancellationToken cancellationToken)
    {
        var ids = request.StageIds.ToArray();
        return context.ExecuteInTransactionAsync<int>(
            async ct =>
            {
                // One statement for every piece on the stages: each takes its own stage's name (a correlated subquery
                // on the tenant's stages) and leaves the stage in the same statement — SQL Server reads every
                // right-hand side before the row changes. No order is loaded and no step recorded; StageSetAt stays
                // as it was.
                await context
                    .TrackedOrderLines.IgnoreAutoIncludes()
                    .Where(l => ids.Contains(l.ProductionStageId!.Value))
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(
                                    l => l.RetiredStageName,
                                    l =>
                                        context
                                            .ProductionStages.Where(s => s.Id == l.ProductionStageId)
                                            .Select(s => s.Name)
                                            .FirstOrDefault()
                                )
                                .SetProperty(l => l.ProductionStageId, (int?)null),
                        ct
                    );

                var deleted = await context.ProductionStages.Where(s => ids.Contains(s.Id)).ExecuteDeleteAsync(ct);
                return deleted == 0 ? Result.Failure<int>(OrderTrackingErrors.StageNotFound) : Result.Success(deleted);
            },
            cancellationToken
        );
    }
}
