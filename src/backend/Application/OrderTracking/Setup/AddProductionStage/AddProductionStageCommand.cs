using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.AddProductionStage;

/// <summary>
/// Adds a production stage by its name — the quick add of the stage pickers, open to every tenant role. It takes a name
/// and nothing else, so it can neither rename, recolour nor delete a stage: a taken name is refused, never updated.
/// Answers the new stage, in the default colour.
/// </summary>
public sealed record AddProductionStageCommand(string Name) : ICommand<ProductionStageDto>, ITenantScoped;

internal sealed class AddProductionStageCommandHandler(IApplicationDbContext context)
    : ICommandHandler<AddProductionStageCommand, ProductionStageDto>
{
    public async Task<Result<ProductionStageDto>> Handle(
        AddProductionStageCommand request,
        CancellationToken cancellationToken
    )
    {
        var name = request.Name.Trim();
        if (await ProductionStageLookup.NameTakenAsync(context, name, null, cancellationToken))
            return Result.Failure<ProductionStageDto>(OrderTrackingErrors.DuplicateName);

        // Nothing reads the order — every list is alphabetical — so a quick-added stage takes the first place.
        var stage = ProductionStage.Create(name, 0, StageColor.Orange);
        context.ProductionStages.Add(stage);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tab added the same name at the same moment: the (tenant, name) unique index kept the second
            // stage out. Asked of the database, not the exception — anything else is a real failure.
            if (await ProductionStageLookup.NameTakenAsync(context, name, null, CancellationToken.None))
                return Result.Failure<ProductionStageDto>(OrderTrackingErrors.DuplicateName);
            throw;
        }

        return new ProductionStageDto(stage.Id, stage.Name, stage.SortOrder, stage.Color);
    }
}
