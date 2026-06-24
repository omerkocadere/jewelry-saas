using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.SetActive;

/// <summary>Activates or deactivates a render preset. Deactivated presets can no longer be selected for new
/// jobs but existing jobs keep their reference. SuperAdmin-only.</summary>
public sealed record SetAiStudioPresetActiveCommand(int Id, bool IsActive) : ICommand, ICacheInvalidating
{
    public IReadOnlyCollection<string> InvalidationTags => [CacheTags.AiStudioPresets];
}

internal sealed class SetAiStudioPresetActiveCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetAiStudioPresetActiveCommand>
{
    public async Task<Result> Handle(SetAiStudioPresetActiveCommand request, CancellationToken cancellationToken)
    {
        var preset = await dbContext.AiStudioPresets.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
        if (preset is null)
            return Result.Failure(PresetErrors.NotFound(request.Id));

        if (request.IsActive)
            preset.Activate();
        else
            preset.Deactivate();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
