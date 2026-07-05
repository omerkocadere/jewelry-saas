using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.RemoveThumbnail;

/// <summary>Removes a scene tile's thumbnail: clears the pointer, then deletes the S3 object best-effort.
/// Idempotent — removing an already-bare tile succeeds. The grid falls back to its placeholder. SuperAdmin-only.</summary>
public sealed record RemoveSceneFamilyThumbnailCommand(int Id) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioScenes];
}

internal sealed class RemoveSceneFamilyThumbnailCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets
) : ICommandHandler<RemoveSceneFamilyThumbnailCommand>
{
    public async Task<Result> Handle(RemoveSceneFamilyThumbnailCommand request, CancellationToken cancellationToken)
    {
        var scene = await dbContext.SceneFamilies.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (scene is null)
            return Result.Failure(SceneFamilyErrors.NotFound(request.Id));

        var key = scene.ThumbnailKey;
        if (key is null)
            return Result.Success();

        // Clear the pointer first, delete after: a failed delete leaves one orphaned object (cost only),
        // never a tile pointing at a deleted thumbnail.
        scene.SetThumbnail(null);
        await dbContext.SaveChangesAsync(cancellationToken);
        await assets.DeleteAsync(key, cancellationToken); // best-effort; failures are logged inside

        return Result.Success();
    }
}
