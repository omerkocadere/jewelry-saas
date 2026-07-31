using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.UploadThumbnail;

/// <summary>
/// Uploads (or replaces) a creative direction's thumbnail. The image is validated/normalized/re-encoded and
/// stored under a fresh versioned S3 key — the direction then points at the new object and the previous one
/// is deleted best-effort, so CDN caches can never serve a stale thumbnail. Returns the new public URL so the
/// admin grid refreshes instantly without refetching the catalog. SuperAdmin-only.
/// </summary>
public sealed record UploadCreativeDirectionThumbnailCommand(string Key, Stream Content)
    : ICommand<string>,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioDirections];
}

internal sealed class UploadCreativeDirectionThumbnailCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets
) : ICommandHandler<UploadCreativeDirectionThumbnailCommand, string>
{
    public async Task<Result<string>> Handle(
        UploadCreativeDirectionThumbnailCommand request,
        CancellationToken cancellationToken
    )
    {
        var key = request.Key.Trim().ToLowerInvariant();
        var direction = await dbContext.CreativeDirections.FirstOrDefaultAsync(
            d => d.Key == key,
            cancellationToken
        );
        if (direction is null)
            return Result.Failure<string>(CreativeDirectionErrors.NotFound(key));

        // Shared validate→decode→normalize→encode→store pipeline, encoded at display (not tile) quality/size —
        // this is a prominent, hover-zoomed cover photo (SuperAdmin catalog + tenant direction picker), not a
        // small UI icon. The S3 path segment ("scenes/…") predates the direction catalog and is left as-is —
        // an Infrastructure storage-layout detail with no bearing on image quality.
        var upload = await assets.UploadDirectionCoverAsync(direction.Key, request.Content, cancellationToken);
        if (upload.IsFailure)
            return Result.Failure<string>(upload.Error);

        // Commit the pointer swap BEFORE deleting the old object: if the delete fails, the worst case is one
        // orphaned object (cost only) — never a direction referencing a thumbnail that no longer exists.
        var previousKey = direction.ThumbnailKey;
        direction.SetThumbnail(upload.Value);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (previousKey is not null)
            await assets.DeleteAsync(previousKey, cancellationToken); // best-effort; failures are logged inside

        return assets.GetAssetUrl(upload.Value);
    }
}
