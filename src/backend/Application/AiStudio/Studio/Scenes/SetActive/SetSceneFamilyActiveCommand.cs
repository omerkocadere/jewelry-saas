using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.SetActive;

/// <summary>Activates or deactivates a scene tile. Deactivated tiles can no longer be selected for new jobs
/// but existing jobs keep their reference. SuperAdmin-only.</summary>
public sealed record SetSceneFamilyActiveCommand(int Id, bool IsActive) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioScenes];
}

internal sealed class SetSceneFamilyActiveCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetSceneFamilyActiveCommand>
{
    public async Task<Result> Handle(SetSceneFamilyActiveCommand request, CancellationToken cancellationToken)
    {
        var scene = await dbContext.SceneFamilies.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (scene is null)
            return Result.Failure(SceneFamilyErrors.NotFound(request.Id));

        if (request.IsActive)
            scene.Activate();
        else
            scene.Deactivate();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
