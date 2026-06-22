using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Delete;

/// <summary>
/// Permanently removes one library asset: commits the row deletion first, then deletes the stored S3 object
/// as a best-effort follow-up. Tenant-scoped — the global filter ensures a tenant can only delete its own
/// assets. The DB is the source of truth for what the library contains, so it is committed first (mirrors the
/// product-image and job-cleanup paths); a failed storage delete then leaves at most an orphaned object
/// (storage cost only, surfaced by the StorageDeletionsFailed metric) rather than a committed row pointing at
/// a file that is already gone — the more user-visible failure.
/// </summary>
public sealed record DeleteAiStudioAssetCommand(int AssetId) : ICommand, ITenantScoped;

internal sealed class DeleteAiStudioAssetCommandHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : ICommandHandler<DeleteAiStudioAssetCommand>
{
    public async Task<Result> Handle(DeleteAiStudioAssetCommand request, CancellationToken cancellationToken)
    {
        var asset = await dbContext.AiStudioAssets.FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);
        if (asset is null)
            return Result.Failure(AiStudioErrors.AssetNotFound(request.AssetId));

        // Capture the key before the entity is detached, then commit the removal. If SaveChanges fails the
        // object is left untouched, so there is never a committed row pointing at a deleted file.
        var assetKey = asset.AssetKey;
        dbContext.AiStudioAssets.Remove(asset);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Best-effort cleanup: DeleteAsync is idempotent and logs/metrics its own failures. The row is already
        // gone from the user's library, so a storage fault must not fail the command. CancellationToken.None:
        // the commit succeeded, so a cancellation now must not skip cleanup and orphan the object.
        await assets.DeleteAsync(assetKey, CancellationToken.None);

        return Result.Success();
    }
}
