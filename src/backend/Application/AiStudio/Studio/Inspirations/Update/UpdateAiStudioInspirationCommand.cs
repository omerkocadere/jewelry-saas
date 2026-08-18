using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

/// <summary>Edits a curated inspiration's presentation — its caption and the curator's internal note, both
/// optional. SuperAdmin-only. The image and the recipe are immutable once promoted: changing them would silently
/// alter what every tenant who already rendered from this row was shown. Gallery position is not editable either
/// and has no column — see the entity for why.</summary>
public sealed record UpdateAiStudioInspirationCommand(int Id, string? Title, string? Note) : ICommand;

internal sealed class UpdateAiStudioInspirationCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateAiStudioInspirationCommand>
{
    public async Task<Result> Handle(UpdateAiStudioInspirationCommand request, CancellationToken cancellationToken)
    {
        var inspiration = await dbContext.AiStudioInspirations.FirstOrDefaultAsync(
            i => i.Id == request.Id,
            cancellationToken
        );
        if (inspiration is null)
            return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

        // Blank clears both — the curator dropping a caption is an edit, not an omission.
        inspiration.Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        inspiration.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
