using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Update;

/// <summary>Updates an existing render preset (every field except the immutable Key). SuperAdmin-only.</summary>
public sealed record UpdateAiStudioPresetCommand(
    int Id,
    string DisplayName,
    string Description,
    PresetGroup Group,
    int SortOrder,
    PresetRenderProfile Profile,
    string? ThumbnailKey = null
) : ICommand, ICacheInvalidating
{
    public IReadOnlyCollection<string> InvalidationTags => [CacheTags.AiStudioPresets];
}

internal sealed class UpdateAiStudioPresetCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateAiStudioPresetCommand>
{
    public async Task<Result> Handle(UpdateAiStudioPresetCommand request, CancellationToken cancellationToken)
    {
        var preset = await dbContext.AiStudioPresets.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
        if (preset is null)
            return Result.Failure(PresetErrors.NotFound(request.Id));

        preset.Update(
            request.DisplayName,
            request.Description,
            request.Group,
            request.SortOrder,
            request.Profile,
            request.ThumbnailKey
        );

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
