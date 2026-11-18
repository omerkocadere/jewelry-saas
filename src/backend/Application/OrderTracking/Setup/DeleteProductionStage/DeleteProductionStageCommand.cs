using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStage;

/// <summary>
/// Removes a stage no piece stands on — one added by mistake. A stage a piece stands on is refused with the count: the
/// tenant turns it off ("Kullanımda") instead, and the piece still reads where it is.
/// </summary>
public sealed record DeleteProductionStageCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteProductionStageCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteProductionStageCommand>
{
    public async Task<Result> Handle(DeleteProductionStageCommand request, CancellationToken cancellationToken)
    {
        var stage = await context.ProductionStages.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (stage is null)
            return Result.Failure(OrderTrackingErrors.StageNotFound);

        var pieces = await context
            .TrackedOrders.SelectMany(o => o.Lines)
            .CountAsync(l => l.ProductionStageId == request.Id, cancellationToken);
        if (pieces > 0)
            return Result.Failure(OrderTrackingErrors.StageInUse(pieces));

        context.ProductionStages.Remove(stage);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
