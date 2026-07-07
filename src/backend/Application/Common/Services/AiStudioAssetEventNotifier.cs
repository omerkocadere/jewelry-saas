using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.Common.Services;

/// <summary>
/// Best-effort, post-commit publisher of AI Studio asset analytics events (like-rate log). Call AFTER the
/// business action has committed; failures are swallowed and logged — analytics may never break or roll
/// back the action it observes. Mirrors <see cref="SubscriptionStatusChangeNotifier"/>.
/// </summary>
public sealed partial class AiStudioAssetEventNotifier(IPublisher publisher, ILogger<AiStudioAssetEventNotifier> logger)
{
    public async Task NotifyAsync(AiStudioAsset asset, AiStudioAssetEventType eventType)
    {
        // Post-commit and intentionally best-effort: the analytics log observes the action, it must never
        // fail or roll it back. CancellationToken.None — the action already committed, so a caller
        // cancellation must not drop the fact.
        try
        {
            await publisher.Publish(new AiStudioAssetEventOccurred(asset, eventType), CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogPublishFailed(logger, ex, eventType, asset.Id);
        }
    }

    /// <summary>
    /// Batched sibling of <see cref="NotifyAsync"/> for when several assets share the same fact at the same
    /// instant (a render job's freshly-produced variations) — one publish (and, on the write side, one
    /// SaveChanges) instead of one per asset. No-ops for an empty set.
    /// </summary>
    public async Task NotifyManyAsync(ICollection<AiStudioAsset> assets, AiStudioAssetEventType eventType)
    {
        if (assets.Count == 0)
            return;

        try
        {
            await publisher.Publish(new AiStudioAssetEventsOccurred(assets, eventType), CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogPublishManyFailed(logger, ex, eventType, assets.Count);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Failed to record AI Studio asset event {EventType} for asset {AssetId}")]
    private static partial void LogPublishFailed(
        ILogger logger,
        Exception ex,
        AiStudioAssetEventType eventType,
        int assetId
    );

    [LoggerMessage(LogLevel.Warning, "Failed to record AI Studio asset event {EventType} for {Count} asset(s)")]
    private static partial void LogPublishManyFailed(
        ILogger logger,
        Exception ex,
        AiStudioAssetEventType eventType,
        int count
    );
}
