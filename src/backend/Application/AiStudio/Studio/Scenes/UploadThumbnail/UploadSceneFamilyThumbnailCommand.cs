using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.UploadThumbnail;

/// <summary>
/// Uploads (or replaces) a scene tile's thumbnail. The image is validated/normalized/re-encoded and stored
/// under a fresh versioned S3 key — the tile then points at the new object and the previous one is deleted
/// best-effort, so CDN caches can never serve a stale thumbnail. Returns the new public URL so the admin
/// grid refreshes instantly without refetching the catalog. SuperAdmin-only.
/// </summary>
public sealed record UploadSceneFamilyThumbnailCommand(int Id, Stream Content) : ICommand<string>, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioScenes];
}

internal sealed class UploadSceneFamilyThumbnailCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets
) : ICommandHandler<UploadSceneFamilyThumbnailCommand, string>
{
    public async Task<Result<string>> Handle(
        UploadSceneFamilyThumbnailCommand request,
        CancellationToken cancellationToken
    )
    {
        var scene = await dbContext.SceneFamilies.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (scene is null)
            return Result.Failure<string>(SceneFamilyErrors.NotFound(request.Id));

        var upload = await assets.UploadSceneThumbnailAsync(scene.Key, request.Content, cancellationToken);
        if (upload.IsFailure)
            return Result.Failure<string>(upload.Error);

        // Commit the pointer swap BEFORE deleting the old object: if the delete fails, the worst case is one
        // orphaned object (cost only) — never a tile referencing a thumbnail that no longer exists.
        var previousKey = scene.ThumbnailKey;
        scene.SetThumbnail(upload.Value);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (previousKey is not null)
            await assets.DeleteAsync(previousKey, cancellationToken); // best-effort; failures are logged inside

        return assets.GetAssetUrl(upload.Value);
    }
}
