using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Studio.Download;

/// <summary>
/// Exports one library asset at the requested size (resize is free — 0 credits). Tenant-scoped: the global
/// filter ensures a tenant can only export its own assets. Returns the image bytes + download metadata; the
/// endpoint streams them as a file.
/// <para>Also reachable by a SuperAdmin curating the inspiration gallery, for whom the global filter is a no-op
/// and "their own assets" therefore means any tenant's — which is the intent. See the analytics guard below for
/// the one thing that has to change because of it.</para>
/// </summary>
public sealed record DownloadAiStudioAssetQuery(int AssetId, AiStudioExportFormat Format)
    : IQuery<AiStudioFileDownload>,
        ITenantScoped;

internal sealed class DownloadAiStudioAssetQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    AiStudioAssetEventNotifier eventNotifier,
    ICurrentUser currentUser
) : IQueryHandler<DownloadAiStudioAssetQuery, AiStudioFileDownload>
{
    public async Task<Result<AiStudioFileDownload>> Handle(
        DownloadAiStudioAssetQuery request,
        CancellationToken cancellationToken
    )
    {
        var asset = await dbContext
            .AiStudioAssets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);

        if (asset is null)
            return Result.Failure<AiStudioFileDownload>(AiStudioErrors.AssetNotFound(request.AssetId));

        var maxSize = MaxSizeFor(request.Format);
        var download = await assets.DownloadResizedAsync(asset.AssetKey, maxSize, cancellationToken);
        if (download.IsFailure)
            return Result.Failure<AiStudioFileDownload>(download.Error);

        // Branded prefix + the asset row id and nothing else: a jeweler can hand a downloaded file back and
        // it resolves to exactly one library row. The Angular download menu saves under the same name, so
        // the two routes to the same image never disagree.
        var fileName = $"kuyumsmart-ai-{asset.Id}.webp";

        // Analytics fact from a QUERY handler — a deliberate exception to CQRS purity: the download IS the
        // signal ("took it to use it") and this streaming endpoint is its only observation point. Best-effort
        // via the notifier, so a stats hiccup can never fail the export.
        //
        // Only when the caller OWNS the image. The event is stamped with the asset's tenant id, so a SuperAdmin
        // browsing candidates for the inspiration gallery would otherwise write fake positive votes into that
        // tenant's like-rate — corrupting the very dashboard (/platform/ai-studio-stats) the playbook §8 treats as
        // the authority for validating creative decisions. Comparing tenant ids rather than negating IsSuperAdmin
        // is the right predicate: it is true for exactly the caller whose signal this is.
        if (currentUser.TenantId == asset.TenantId)
            await eventNotifier.NotifyAsync(asset, AiStudioAssetEventType.Downloaded);

        // Hand the stream straight to the endpoint — it's already a seekable, position-0 MemoryStream (S3 fetch
        // and resize both buffer in memory). Do NOT dispose it here: ownership transfers to Results.File, which
        // disposes it after the response is written. Buffering it into a byte[] would just hold the image in
        // memory a second (and third) time for no benefit.
        return new AiStudioFileDownload(download.Value, fileName, "image/webp");
    }

    /// <summary>
    /// Longest-side pixel bound per format; null = original (no resize). Exhaustive over the enum: the
    /// validator (<see cref="DownloadAiStudioAssetQueryValidator"/>) guarantees only defined members reach
    /// here, so the default arm is unreachable for valid input — it throws to surface a future export format
    /// that was added to the enum but not mapped here, instead of silently serving the full-size original.
    /// </summary>
    private static int? MaxSizeFor(AiStudioExportFormat format) =>
        format switch
        {
            AiStudioExportFormat.Original => null,
            AiStudioExportFormat.Web2048 => 2048,
            AiStudioExportFormat.Web1024 => 1024,
            AiStudioExportFormat.Social1080 => 1080,
            AiStudioExportFormat.Preview512 => 512,
            AiStudioExportFormat.Thumbnail256 => 256,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unmapped AI Studio export format."),
        };
}
