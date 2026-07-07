using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.Events;

/// <summary>
/// The single writer of the like-rate analytics log: turns every published asset event into one append-only
/// <see cref="AiStudioAssetEvent"/> row, denormalizing the asset's birth identity (scene/pose/palette/…)
/// so aggregation never needs the asset row or JSON parsing. Runs post-commit via the best-effort notifier —
/// a failure here is logged by the notifier and never fails the business action.
/// </summary>
internal sealed class RecordAiStudioAssetEvent(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : INotificationHandler<AiStudioAssetEventOccurred>,
        INotificationHandler<AiStudioAssetEventsOccurred>
{
    public async Task Handle(AiStudioAssetEventOccurred notification, CancellationToken cancellationToken)
    {
        dbContext.AiStudioAssetEvents.Add(
            await BuildEventAsync(notification.Asset, notification.Type, cancellationToken)
        );
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task Handle(AiStudioAssetEventsOccurred notification, CancellationToken cancellationToken)
    {
        // Same fact, N assets (a render job's variations, all Produced together) — one round-trip instead of
        // N publish+insert+SaveChanges cycles.
        foreach (var asset in notification.Assets)
            dbContext.AiStudioAssetEvents.Add(await BuildEventAsync(asset, notification.Type, cancellationToken));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<AiStudioAssetEvent> BuildEventAsync(
        AiStudioAsset asset,
        AiStudioAssetEventType eventType,
        CancellationToken cancellationToken
    )
    {
        // Recipe-less rows (legacy/stub) degrade to empty dimensions rather than being dropped — the
        // scene/role/channel columns still carry them in the aggregates.
        var recipe = RenderRecipe.FromJson(asset.RecipeJson);

        // The jewelry type lives on the job, not the asset. Resolved here (loaded navigation first, tiny
        // indexed lookup otherwise) so publish sites stay one line and never plumb the type through.
        var jewelryType =
            asset.Job?.JewelryType
            ?? await dbContext
                .AiStudioJobs.Where(j => j.Id == asset.JobId)
                .Select(j => j.JewelryType)
                .FirstOrDefaultAsync(cancellationToken);

        return new AiStudioAssetEvent
        {
            TenantId = asset.TenantId,
            AssetId = asset.Id,
            JobId = asset.JobId,
            EventType = eventType,
            OccurredAt = timeProvider.GetUtcNow(),
            SceneKey = asset.SceneKeySnapshot,
            Role = asset.Role,
            Channel = asset.Channel,
            JewelryType = jewelryType,
            Placement = recipe?.Placement ?? string.Empty,
            Palette = recipe?.Palette ?? string.Empty,
            Props = recipe?.Props ?? string.Empty,
            Lighting = recipe?.Lighting ?? string.Empty,
        };
    }
}
