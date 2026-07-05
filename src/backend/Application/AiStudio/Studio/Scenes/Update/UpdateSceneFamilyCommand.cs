using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Update;

/// <summary>Updates an existing scene tile — every field except the immutable Key and the thumbnail, which is
/// owned by the dedicated upload/remove endpoints (clients never handle raw S3 keys). SuperAdmin-only.</summary>
public sealed record UpdateSceneFamilyCommand(
    int Id,
    string DisplayName,
    string Description,
    SceneCategory Category,
    int SortOrder,
    SceneContent Content
) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioScenes];
}

internal sealed class UpdateSceneFamilyCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateSceneFamilyCommand>
{
    public async Task<Result> Handle(UpdateSceneFamilyCommand request, CancellationToken cancellationToken)
    {
        var scene = await dbContext.SceneFamilies.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (scene is null)
            return Result.Failure(SceneFamilyErrors.NotFound(request.Id));

        scene.Update(request.DisplayName, request.Description, request.Category, request.SortOrder, request.Content);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
