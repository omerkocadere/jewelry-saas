using MediatR;

namespace KuyumSmart.Domain.AiStudio.Studio.Events;

/// <summary>
/// Batched sibling of <see cref="AiStudioAssetEventOccurred"/>: published once for a whole set of variations
/// that share the same fact at the same instant (a render job's <c>Produced</c> assets), so the recording
/// handler writes them in one round-trip instead of one publish+insert+SaveChanges per asset.
/// </summary>
public sealed record AiStudioAssetEventsOccurred(ICollection<AiStudioAsset> Assets, AiStudioAssetEventType Type)
    : INotification;
