using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;

/// <summary>Adds a production stage ("P18", "Sevke hazır"), or renames or recolours one. Answers its id.</summary>
public sealed record SaveProductionStageCommand(int? Id, string Name, int SortOrder, StageColor Color)
    : ICommand<int>,
        ITenantScoped;

internal sealed class SaveProductionStageCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveProductionStageCommand, int>
{
    public async Task<Result<int>> Handle(SaveProductionStageCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await ProductionStageLookup.NameTakenAsync(context, name, request.Id, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.DuplicateName);

        ProductionStage stage;
        if (request.Id is { } id)
        {
            var found = await context.ProductionStages.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (found is null)
                return Result.Failure<int>(OrderTrackingErrors.StageNotFound);
            stage = found;
            stage.Update(name, request.SortOrder, request.Color);
        }
        else
        {
            stage = ProductionStage.Create(name, request.SortOrder, request.Color);
            context.ProductionStages.Add(stage);
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tab took the name at the same moment: the (tenant, name) unique index kept this one out. Asked of
            // the database, not the exception — anything else is a real failure.
            if (await ProductionStageLookup.NameTakenAsync(context, name, request.Id, CancellationToken.None))
                return Result.Failure<int>(OrderTrackingErrors.DuplicateName);
            throw;
        }

        return stage.Id;
    }
}
