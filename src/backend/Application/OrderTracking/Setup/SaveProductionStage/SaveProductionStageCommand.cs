using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;

/// <summary>
/// Adds a production stage ("P18", "Sevke hazır"), or changes one — retiring it keeps the pieces already on it. Answers
/// its id.
/// </summary>
public sealed record SaveProductionStageCommand(int? Id, string Name, int SortOrder, bool IsReadyToShip, bool IsActive)
    : ICommand<int>,
        ITenantScoped;

internal sealed class SaveProductionStageCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveProductionStageCommand, int>
{
    public async Task<Result<int>> Handle(SaveProductionStageCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await context.ProductionStages.AnyAsync(s => s.Name == name && s.Id != request.Id, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.DuplicateName);

        ProductionStage stage;
        if (request.Id is { } id)
        {
            var found = await context.ProductionStages.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (found is null)
                return Result.Failure<int>(OrderTrackingErrors.StageNotFound);
            stage = found;
            stage.Update(name, request.SortOrder, request.IsReadyToShip, request.IsActive);
        }
        else
        {
            stage = ProductionStage.Create(name, request.SortOrder, request.IsReadyToShip, request.IsActive);
            context.ProductionStages.Add(stage);
        }

        await context.SaveChangesAsync(cancellationToken);
        return stage.Id;
    }
}
