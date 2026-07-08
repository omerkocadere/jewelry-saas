using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.Favorite;

/// <summary>
/// Marks or unmarks one library asset as a favorite. Idempotent (an explicit target state, not a toggle, so a
/// retried or out-of-order request can't flip it the wrong way). Tenant-scoped — the global tenant filter means
/// a caller can only touch its own assets. The library list is not cached, so no cache invalidation is needed.
/// </summary>
public sealed record SetAiStudioAssetFavoriteCommand(int Id, bool IsFavorite) : ICommand, ITenantScoped;

internal sealed class SetAiStudioAssetFavoriteCommandHandler(
    IApplicationDbContext dbContext,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<SetAiStudioAssetFavoriteCommand>
{
    public async Task<Result> Handle(SetAiStudioAssetFavoriteCommand request, CancellationToken cancellationToken)
    {
        var asset = await dbContext.AiStudioAssets.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (asset is null)
            return Result.Failure(AiStudioErrors.AssetNotFound(request.Id));

        // Skip the write when already in the requested state — keeps a spam-clicked star cheap (no redundant
        // UPDATE, and no duplicate analytics fact either).
        if (asset.IsFavorite != request.IsFavorite)
        {
            asset.IsFavorite = request.IsFavorite;
            await dbContext.SaveChangesAsync(cancellationToken);

            await eventNotifier.NotifyAsync(
                asset,
                request.IsFavorite ? AiStudioAssetEventType.Favorited : AiStudioAssetEventType.Unfavorited
            );
        }

        return Result.Success();
    }
}
