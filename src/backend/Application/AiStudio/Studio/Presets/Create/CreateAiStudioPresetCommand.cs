using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Create;

/// <summary>Creates a render preset in the catalog. SuperAdmin-only.</summary>
public sealed record CreateAiStudioPresetCommand(
    string Key,
    string DisplayName,
    string Description,
    PresetGroup Group,
    int SortOrder,
    PresetRenderProfile Profile,
    string? ThumbnailKey = null
) : ICommand<int>, ICacheInvalidating
{
    public IReadOnlyCollection<string> InvalidationTags => [CacheTags.AiStudioPresets];
}

internal sealed class CreateAiStudioPresetCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<CreateAiStudioPresetCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioPresetCommand request, CancellationToken cancellationToken)
    {
        var key = request.Key.Trim().ToLowerInvariant();

        var keyExists = await dbContext.AiStudioPresets.AsNoTracking().AnyAsync(p => p.Key == key, cancellationToken);
        if (keyExists)
            return Result.Failure<int>(PresetErrors.DuplicateKey(key));

        var preset = AiStudioPreset.Create(
            key,
            request.DisplayName,
            request.Description,
            request.Group,
            request.SortOrder,
            request.Profile,
            request.ThumbnailKey
        );

        dbContext.AiStudioPresets.Add(preset);
        await dbContext.SaveChangesAsync(cancellationToken);

        return preset.Id;
    }
}
