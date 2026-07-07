using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.Delete;

/// <summary>
/// Removes one library asset from the tenant's library as a SOFT delete (user decision, 2026-07-06): the
/// SoftDeleteInterceptor converts <c>Remove</c> into IsDeleted=true, the row and its S3 object both stay.
/// Rationale: these are PAID images — a misclick must be recoverable, and usage analytics needs deleted
/// rows (they carry the strongest "disliked" signal; hard-deleting them biased every like-rate upward).
/// The stored WebP is small, so keeping the bytes is the cheap price of restorability; a purge/trash flow
/// can be added later if storage ever matters. Tenant-scoped — the global filter ensures a tenant can only
/// delete its own assets.
/// </summary>
public sealed record DeleteAiStudioAssetCommand(int AssetId) : ICommand, ITenantScoped;

internal sealed class DeleteAiStudioAssetCommandHandler(
    IApplicationDbContext dbContext,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<DeleteAiStudioAssetCommand>
{
    public async Task<Result> Handle(DeleteAiStudioAssetCommand request, CancellationToken cancellationToken)
    {
        var asset = await dbContext.AiStudioAssets.FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);
        if (asset is null)
            return Result.Failure(AiStudioErrors.AssetNotFound(request.AssetId));

        // Soft delete via the interceptor: the entity leaves every filtered query (library, exports, link)
        // but its row, provenance and S3 object survive for restore and analytics.
        dbContext.AiStudioAssets.Remove(asset);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Post-commit analytics: the delete IS the negative vote — the whole reason this stayed soft.
        await eventNotifier.NotifyAsync(asset, AiStudioAssetEventType.Deleted);

        return Result.Success();
    }
}
