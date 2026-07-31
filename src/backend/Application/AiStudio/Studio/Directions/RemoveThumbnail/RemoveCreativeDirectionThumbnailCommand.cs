using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.RemoveThumbnail;

/// <summary>Removes a creative direction's thumbnail: clears the pointer, then deletes the S3 object
/// best-effort. Idempotent — removing an already-bare direction succeeds. The grid falls back to its
/// placeholder. SuperAdmin-only.</summary>
public sealed record RemoveCreativeDirectionThumbnailCommand(string Key) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioDirections];
}

internal sealed class RemoveCreativeDirectionThumbnailCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets
) : ICommandHandler<RemoveCreativeDirectionThumbnailCommand>
{
    public async Task<Result> Handle(
        RemoveCreativeDirectionThumbnailCommand request,
        CancellationToken cancellationToken
    )
    {
        var key = request.Key.Trim().ToLowerInvariant();
        var direction = await dbContext.CreativeDirections.FirstOrDefaultAsync(
            d => d.Key == key,
            cancellationToken
        );
        if (direction is null)
            return Result.Failure(CreativeDirectionErrors.NotFound(key));

        var thumbnailKey = direction.ThumbnailKey;
        if (thumbnailKey is null)
            return Result.Success();

        // Clear the pointer first, delete after: a failed delete leaves one orphaned object (cost only),
        // never a direction pointing at a deleted thumbnail.
        direction.SetThumbnail(null);
        await dbContext.SaveChangesAsync(cancellationToken);
        await assets.DeleteAsync(thumbnailKey, cancellationToken); // best-effort; failures are logged inside

        return Result.Success();
    }
}
