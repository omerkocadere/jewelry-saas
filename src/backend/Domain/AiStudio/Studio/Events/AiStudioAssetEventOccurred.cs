using MediatR;

namespace KuyumSmart.Domain.AiStudio.Studio.Events;

/// <summary>
/// Published post-commit whenever a variation is produced or the jeweler acts on it (favorite, link,
/// download, upscale, edit, reproduce, delete). Same contract as <c>SubscriptionStatusChangedEvent</c>:
/// best-effort, handlers must stay idempotent-ish and non-critical — the business action has already
/// committed and must never be failed by analytics. Carries the loaded asset; the owning job's jewelry
/// type (not on the asset) is resolved by the recording handler — keeping every publish site one line.
/// </summary>
public sealed record AiStudioAssetEventOccurred(AiStudioAsset Asset, AiStudioAssetEventType Type) : INotification;
