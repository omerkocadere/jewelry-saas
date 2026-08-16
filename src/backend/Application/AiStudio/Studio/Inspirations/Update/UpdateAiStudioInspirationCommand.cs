using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

/// <summary>Edits a curated inspiration's presentation — title, internal note, manual ordering. SuperAdmin-only.
/// The image and the recipe are immutable once promoted: changing them would silently alter what every tenant
/// who already rendered from this row was shown.</summary>
public sealed record UpdateAiStudioInspirationCommand(int Id, string Title, string? Note, int SortOrder) : ICommand;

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

        inspiration.Title = request.Title.Trim();
        inspiration.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        inspiration.SortOrder = request.SortOrder;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
